import { defineStore } from 'pinia';
import { computed, ref, shallowRef } from 'vue';
import { listBookmarks } from '@/api/bookmarks.js';
import { fileDownloadUrl, getBook, listBooksByIds } from '@/api/books.js';
import { answerLimit, ApiError, apiGet, apiGetFile, quietWatch } from '@/api/client.js';
import { listFileStates } from '@/api/files.js';
import { getProgress } from '@/api/progress.js';
import { deleteRecord, listRecords, putRecord, recordKey } from '@/offline/records.js';
import { platform } from '@/platform/index.js';
import { isComicFile, readChoice } from '@/reader/bookFile.js';
import { fontFiles } from '@/reader/readingFonts.js';
import { useLiveStore } from './live.js';
import { toast } from '@/ui/toast.js';
import { useReadingSettingsStore } from './readingSettings.js';

// Books downloaded to this device to read offline. Each is one file (the one Read would
// open), kept in the
// platform's storage at downloads/<userId>/<name>, with a record (offline/records.js):
//   key, userId, bookId, editionId, fileId, format
//   name                the stored file's name ('<fileId>-<sha8>' once known)
//   sha256, size, received
//   state               'waiting' | 'downloading' | 'paused' (no connection) | 'failed' | 'done'
//   problem             with 'failed': 'space' (the device is full) or 'error'
//   queuedAt, downloadedAt
//   summary             the book as cards show it (the book list's shape)
//   details, progress   the book's details and progress, for opening the reader offline;
//                       refreshed whenever the reader opens it online, and the progress
//                       also as the reader reads and on this user's progress hints
//   bookmarks           the file's bookmarks, likewise
//   comic               a comic's page list ({ readingDirection, pages: [{ entry, ... }] }); null for a book
//   cover               the cover thumbnail itself (a Blob), or null
//   update              a newer copy of a file changed on the server, downloading beside it
//                       ({ name, sha256, size, received, state }); swapped in when complete
// Downloads run one file at a time while the app is open, resuming by range (If-Range on
// the hash, so a file that changed starts over). One that can't reach the server, or hears
// nothing from it for answerLimit, is paused with what it has, and tried again when the
// connection is back or, failing any sign of that, every resumeEvery. Whenever the server answers they're
// checked against it: a changed file downloads again, a gone one is removed (deleted, or
// in a library this user can no longer see), a missing one (within 7 days) stays. The records belong to the signed-in user (App.vue starts and stops
// this with them); Sign out removes them.
//   download(bookId, { editionId })   queue the file Read would open
//   remove(fileId)                     cancel or delete one
//   removeAll(userId)                  every download of that user (Sign out)
//   retry(fileId)
//   whenReady()                        resolves once the records are read at startup
//   forBook(bookId), forFile(fileId)   its record, or null
//   localFile(fileId)                  the downloaded File (null until it's complete)
const commitEvery = 4 * 1024 * 1024;
// How often a paused download is tried again by itself. The browser coming back online and
// the live connection reconnecting both resume it sooner, but a server that takes
// connections and never answers gives neither sign when it's well again.
const resumeEvery = 30000;
const checkBatch = 500;

function nameFor(fileId, sha256) {
  return sha256 ? `${fileId}-${sha256.slice(0, 8)}` : `${fileId}-new`;
}

function unreachable(e) {
  return e instanceof TypeError || e?.unreachable === true;
}

export const useDownloadsStore = defineStore('downloads', () => {
  // fileId -> record, for the signed-in user. Records are plain objects changed in place;
  // `version` moves with every change, and everything that reads a record's fields
  // (forBook, forFile, buttonState, progressOf) depends on it.
  const records = shallowRef(new Map());
  const version = ref(0);
  let userId = null;
  let running = false;
  // The download in progress: { fileId, abort }.
  let active = null;
  let stopListening = null;
  let saveTimer = 0;
  let resumeTimer = 0;

  const supported = platform.storage?.supported === true;
  const list = computed(() => [...records.value.values()]);

  function folder(id = userId) {
    return `downloads/${id}`;
  }

  // Shows a change (a new Map, so computed lists follow).
  function touch() {
    records.value = new Map(records.value);
    version.value++;
  }

  async function save(record) {
    await putRecord(record);
  }

  function set(record) {
    records.value.set(record.fileId, record);
    touch();
  }

  // --- Starting and stopping with the signed-in user (App.vue) ---

  // Resolves once the signed-in user's records are read (start() is still reading them
  // when the first page asks).
  let ready = Promise.resolve();
  function whenReady() {
    return ready;
  }

  function start(id) {
    if (!supported || userId === id) {
      return;
    }
    stop();
    userId = id;
    ready = load(id).catch(() => {});
  }

  async function load(id) {
    let found = [];
    try {
      found = await listRecords(id);
    } catch {
      // No IndexedDB (a private window): nothing downloaded.
    }
    if (userId !== id) {
      return;
    }
    // The browser may have cleared stored files (storage pressure): a record whose file
    // is gone shows as not downloaded. Files with no record (a crash between the two) go.
    const names = new Set(await platform.storage.list(folder(id)));
    const kept = new Map();
    for (const record of found) {
      if (record.state === 'done') {
        const file = names.has(record.name) ? await platform.storage.read(`${folder(id)}/${record.name}`) : null;
        if (!file || file.size !== record.size) {
          await deleteRecord(record.key);
          continue;
        }
      } else if (record.state === 'downloading') {
        record.state = 'waiting';
      }
      if (record.update?.state === 'downloading') {
        record.update.state = 'waiting';
      }
      kept.set(record.fileId, record);
    }
    const used = new Set([...kept.values()].flatMap((r) => [r.name, r.update?.name]).filter(Boolean));
    for (const name of names) {
      if (!used.has(name)) {
        await platform.storage.remove(`${folder(id)}/${name}`);
      }
    }
    records.value = kept;

    const live = useLiveStore();
    stopListening = live.subscribe((hint) => {
      if (hint.type === 'reconnected') {
        check();
        pump();
      } else if (hint.type === 'account') {
        // The libraries this user sees may have changed: a download from one that was
        // taken away goes now, even with the app in the background.
        check();
      } else if (hint.type === 'books') {
        const ids = new Set([...hint.updated, ...hint.removed]);
        if (list.value.some((r) => ids.has(r.bookId))) {
          check();
        }
      } else if (hint.type === 'progress') {
        followProgress(hint.bookIds ?? []);
      }
    });
    window.addEventListener('online', pump);
    check();
    pump();
  }

  function stop() {
    active?.abort();
    active = null;
    stopListening?.();
    stopListening = null;
    window.removeEventListener('online', pump);
    clearTimeout(saveTimer);
    clearTimeout(resumeTimer);
    userId = null;
    records.value = new Map();
  }

  // --- Queueing ---

  // What downloading a book would store: { bookId, details, progress, file } (file: the
  // edition's file Read would open), or null when it has nothing to read.
  async function plan(bookId, { editionId = null } = {}) {
    const [details, progress] = await Promise.all([getBook(bookId), getProgress(bookId)]);
    const choice = readChoice(details, progress, { editionId });
    return choice ? { bookId: Number(bookId), details, progress, editionId: choice.edition.id, file: choice.file } : null;
  }

  // Several books at once (a series' Download unread): their plans, leaving out ones already
  // downloaded or with nothing to read, and the bytes they'd take. A few requests at a time.
  async function planMany(bookIds) {
    const plans = [];
    const queue = [...bookIds];
    async function next() {
      while (queue.length) {
        const found = await plan(queue.shift());
        if (found && !records.value.has(found.file.id)) {
          plans.push(found);
        }
      }
    }
    await Promise.all(Array.from({ length: 4 }, next));
    const order = new Map(bookIds.map((id, i) => [Number(id), i]));
    plans.sort((a, b) => order.get(a.bookId) - order.get(b.bookId));
    return { plans, bytes: plans.reduce((sum, p) => sum + (p.file.sizeBytes ?? 0), 0) };
  }

  // Queues planned books; once every one is done (or gone), a toast says so: `done(count)`
  // is its text ("Downloaded 12 volumes").
  async function downloadMany(plans, { done } = {}) {
    const fileIds = new Set();
    for (const planned of plans) {
      const record = await download(planned.bookId, { planned });
      if (record) {
        fileIds.add(record.fileId);
      }
    }
    if (fileIds.size && done) {
      batches.push({ fileIds, done });
      settleBatches();
    }
  }

  // A batch whose files are all finished (or removed) gets its toast.
  const batches = [];
  function settleBatches() {
    for (const batch of [...batches]) {
      const left = [...batch.fileIds].filter((id) => records.value.get(id) && records.value.get(id).state !== 'done');
      if (left.length === 0) {
        batches.splice(batches.indexOf(batch), 1);
        const count = [...batch.fileIds].filter((id) => records.value.get(id)?.state === 'done').length;
        if (count) {
          toast(batch.done(count));
        }
      }
    }
  }

  async function download(bookId, { editionId = null, planned = null } = {}) {
    if (!supported || !userId) {
      throw new Error('Downloads aren’t available in this browser.');
    }
    const owner = userId;
    const found = planned ?? (await plan(bookId, { editionId }));
    const { details, progress } = found ?? {};
    const choice = found ? { edition: { id: found.editionId }, file: found.file } : null;
    if (!choice) {
      throw new Error('This book has nothing to read.');
    }
    const { edition, file } = choice;
    const existing = records.value.get(file.id);
    if (existing) {
      return existing;
    }
    const [summaries, bookmarks, comic] = await Promise.all([
      listBooksByIds([bookId]).then((r) => r.books),
      listBookmarks(bookId, file.id).then((r) => r.bookmarks),
      isComicFile(file) ? apiGet(`/api/books/v1/${bookId}/files/${file.id}/pages`) : null,
    ]);
    const summary = summaries[0] ?? null;
    const record = {
      key: recordKey(owner, file.id),
      userId: owner,
      bookId: Number(bookId),
      editionId: edition.id,
      fileId: file.id,
      format: file.format,
      name: nameFor(file.id, null),
      sha256: null,
      size: file.sizeBytes,
      received: 0,
      state: 'waiting',
      problem: null,
      queuedAt: Date.now(),
      downloadedAt: null,
      summary,
      details,
      progress,
      bookmarks,
      comic,
      cover: await coverBlob(summary?.coverUrl),
      update: null,
    };
    if (userId !== owner) {
      return null;
    }
    await save(record);
    set(record);
    platform.storage.persist();
    pump();
    return record;
  }

  async function coverBlob(url) {
    if (!url) {
      return null;
    }
    try {
      return await apiGetFile(url);
    } catch {
      return null;
    }
  }

  // Cancels one still downloading, or removes a downloaded one.
  async function remove(fileId) {
    const record = records.value.get(fileId);
    if (!record) {
      return;
    }
    if (active?.fileId === fileId) {
      active.abort();
    }
    records.value.delete(fileId);
    touch();
    settleBatches();
    await deleteRecord(record.key);
    await platform.storage.remove(`${folder(record.userId)}/${record.name}`);
    if (record.update) {
      await platform.storage.remove(`${folder(record.userId)}/${record.update.name}`);
    }
  }

  // Every download of a user (a deliberate Sign out).
  async function removeAll(id) {
    if (!supported) {
      return;
    }
    if (id === userId) {
      active?.abort();
      records.value = new Map();
    }
    try {
      for (const record of await listRecords(id)) {
        await deleteRecord(record.key);
      }
    } catch {
      // No IndexedDB: nothing was kept.
    }
    await platform.storage.remove(folder(id));
  }

  function retry(fileId) {
    const record = records.value.get(fileId);
    if (record?.state === 'failed') {
      record.state = 'waiting';
      record.problem = null;
      save(record);
      touch();
      pump();
    }
  }

  // --- Downloading, one at a time ---

  function nextJob() {
    const waiting = list.value
      .filter((r) => r.state === 'waiting' || r.state === 'paused' || r.update?.state === 'waiting' || r.update?.state === 'paused')
      .sort((a, b) => a.queuedAt - b.queuedAt);
    const record = waiting[0];
    if (!record) {
      return null;
    }
    const isUpdate = !(record.state === 'waiting' || record.state === 'paused');
    return { record, part: isUpdate ? record.update : record, isUpdate };
  }

  async function pump() {
    if (running || !userId) {
      return;
    }
    running = true;
    clearTimeout(resumeTimer);
    try {
      for (let job = nextJob(); job && userId; job = nextJob()) {
        const outcome = await fetchJob(job);
        if (outcome === 'stop') {
          break;
        }
      }
    } finally {
      running = false;
    }
  }

  // A paused download is tried again in a while (with no network, the browser's `online`
  // does it instead).
  function resumeLater() {
    clearTimeout(resumeTimer);
    resumeTimer = setTimeout(() => {
      if (navigator.onLine) {
        pump();
      } else {
        resumeLater();
      }
    }, resumeEvery);
  }

  // Downloads one file (or a newer copy of one). 'next' to go on with the queue, 'stop'
  // when there's no connection or no space left.
  async function fetchJob({ record, part, isUpdate }) {
    const owner = record.userId;
    const controller = new AbortController();
    // The same controller cancels it and ends it when the server goes quiet.
    const watch = quietWatch(answerLimit, controller);
    active = { fileId: record.fileId, abort: () => controller.abort() };
    part.state = 'downloading';
    touch();
    let writer = null;
    try {
      writer = await platform.storage.open(`${folder(owner)}/${part.name}`, { append: part.received > 0 });
      let from = writer.size;
      const headers = {};
      if (from > 0 && part.sha256) {
        headers.Range = `bytes=${from}-`;
        headers['If-Range'] = `"${part.sha256}"`;
      }
      watch.heard();
      const response = await platform.apiFetch(fileDownloadUrl(record.bookId, record.fileId), { headers, signal: controller.signal });
      watch.heard();
      if (response.status === 404) {
        await writer.abort();
        writer = null;
        await remove(record.fileId);
        return 'next';
      }
      if (!response.ok) {
        throw new ApiError(response.status, 'error', `Download failed: ${response.status}`);
      }
      if (response.status === 200 && from > 0) {
        // The file changed since this download began: start it over.
        await writer.abort();
        writer = await platform.storage.open(`${folder(owner)}/${part.name}`);
        from = 0;
      }
      const sha256 = response.headers.get('ETag')?.replaceAll('"', '') ?? part.sha256;
      if (!part.sha256 || part.sha256 !== sha256) {
        // Named after its hash once that's known, so a changed file never mixes with this one.
        const named = nameFor(record.fileId, sha256);
        if (named !== part.name && named !== record.name && from === 0) {
          await writer.abort();
          await platform.storage.remove(`${folder(owner)}/${part.name}`);
          part.name = named;
          writer = await platform.storage.open(`${folder(owner)}/${part.name}`);
        }
        part.sha256 = sha256;
      }
      const length = Number(response.headers.get('Content-Length'));
      part.size = Number.isFinite(length) && length > 0 ? from + length : part.size;
      part.received = from;
      await save(record);

      const reader = response.body.getReader();
      let sinceCommit = 0;
      for (;;) {
        const { done, value } = await reader.read();
        if (done) {
          break;
        }
        await writer.write(value);
        watch.heard();
        part.received += value.length;
        sinceCommit += value.length;
        if (sinceCommit >= commitEvery) {
          // Written data only lands on close: commit now and then, so a closed app resumes
          // from here rather than from the start.
          await writer.close();
          writer = await platform.storage.open(`${folder(owner)}/${part.name}`, { append: true });
          sinceCommit = 0;
          await save(record);
        }
        showProgress();
      }
      watch.end();
      await writer.close();
      writer = null;
      part.size = part.received;
      if (isUpdate) {
        const old = record.name;
        Object.assign(record, { name: part.name, sha256: part.sha256, size: part.size, received: part.size, update: null });
        record.downloadedAt = Date.now();
        await refreshSnapshot(record);
        await save(record);
        if (old !== record.name) {
          await platform.storage.remove(`${folder(owner)}/${old}`);
        }
      } else {
        record.state = 'done';
        record.downloadedAt = Date.now();
        await save(record);
        keepReadingFont();
      }
      touch();
      settleBatches();
      return 'next';
    } catch (e) {
      watch.end();
      // Ended by the quiet limit, it wasn't cancelled: it's kept and tried again.
      const cancelled = controller.signal.aborted && !watch.quiet;
      if (writer) {
        // Keep what's written (close commits it), unless it was cancelled.
        await (cancelled ? writer.abort() : writer.close()).catch(() => {});
      }
      if (cancelled || !records.value.has(record.fileId)) {
        return 'next';
      }
      if (watch.quiet || unreachable(e)) {
        part.state = 'paused';
        await save(record);
        touch();
        resumeLater();
        return 'stop';
      }
      part.state = 'failed';
      part.problem = e?.name === 'QuotaExceededError' ? 'space' : 'error';
      await save(record);
      touch();
      return part.problem === 'space' ? 'stop' : 'next';
    } finally {
      watch.end();
      active = null;
    }
  }

  // Progress shows at most a few times a second.
  function showProgress() {
    if (!saveTimer) {
      saveTimer = setTimeout(() => {
        saveTimer = 0;
        touch();
      }, 250);
    }
  }

  // The device's current reading font, so a downloaded book shows in it offline (the
  // service worker keeps a font file once it's fetched).
  function keepReadingFont() {
    for (const url of fontFiles(useReadingSettingsStore().settings.font)) {
      fetch(url).catch(() => {});
    }
  }

  // --- Keeping them right ---

  // The details, card and progress fetched again (a changed file may have new pages).
  async function refreshSnapshot(record) {
    try {
      const [details, progress, summaries, comic] = await Promise.all([
        getBook(record.bookId),
        getProgress(record.bookId),
        listBooksByIds([record.bookId]).then((r) => r.books),
        record.comic ? apiGet(`/api/books/v1/${record.bookId}/files/${record.fileId}/pages`) : null,
      ]);
      Object.assign(record, { details, progress, comic, summary: summaries[0] ?? record.summary });
    } catch {
      // Kept as it was; the next online open refreshes it.
    }
  }

  // Asks the server where every downloaded file stands. Fails quietly when it can't answer.
  let checking = null;
  function check() {
    checking ??= runCheck().finally(() => (checking = null));
    return checking;
  }

  async function runCheck() {
    const owner = userId;
    const all = list.value;
    for (let i = 0; i < all.length && userId === owner; i += checkBatch) {
      const batch = all.slice(i, i + checkBatch);
      let states;
      try {
        states = await listFileStates(batch.map((r) => r.fileId));
      } catch {
        return;
      }
      const byId = new Map(states.map((s) => [s.id, s]));
      for (const record of batch) {
        const state = byId.get(record.fileId);
        if (!state) {
          await remove(record.fileId);
        } else if (record.state === 'done' && !state.missing && record.sha256 && state.sha256 !== record.sha256) {
          if (record.update?.sha256 !== state.sha256) {
            if (record.update) {
              await platform.storage.remove(`${folder(owner)}/${record.update.name}`);
            }
            // Beside the current copy, never over it.
            const name = nameFor(record.fileId, state.sha256);
            record.update = { name: name === record.name ? `${name}-b` : name, sha256: state.sha256, size: null, received: 0, state: 'waiting' };
            await save(record);
          }
        }
      }
    }
    touch();
    pump();
  }

  // --- What pages show ---

  // The Download button's state for a record (none without one).
  function buttonState(record) {
    version.value;
    if (!record) {
      return 'none';
    }
    if (record.state === 'failed') {
      return record.problem === 'space' ? 'space' : 'failed';
    }
    return record.state;
  }

  // How far a download has got, 0..1.
  function progressOf(record) {
    version.value;
    return record?.size ? record.received / record.size : 0;
  }

  // Books with a complete download (covers get the mark).
  const downloadedBooks = computed(() => (version.value, new Set(list.value.filter((r) => r.state === 'done').map((r) => r.bookId))));

  // How much the downloads take: { bytes, quota (what the browser allows this site, or null) }.
  async function usage() {
    const bytes = list.value.filter((r) => r.state === 'done').reduce((sum, r) => sum + (r.size ?? 0), 0);
    const estimate = await platform.storage.estimate();
    return { bytes, quota: estimate?.quota ?? null };
  }

  // Online, the Downloads page brings each card (title, cover, progress) up to date.
  async function refreshCards() {
    const ids = [...new Set(list.value.map((r) => r.bookId))];
    for (let i = 0; i < ids.length; i += checkBatch) {
      const { books } = await listBooksByIds(ids.slice(i, i + checkBatch));
      for (const book of books) {
        for (const record of list.value.filter((r) => r.bookId === book.id)) {
          record.summary = book;
          save(record).catch(() => {});
        }
      }
    }
    touch();
  }

  // --- Reading ---

  function forFile(fileId) {
    version.value;
    return records.value.get(Number(fileId)) ?? null;
  }

  function forBook(bookId) {
    version.value;
    return list.value.find((r) => r.bookId === Number(bookId)) ?? null;
  }

  // The downloaded file, or null while it isn't complete (or the browser cleared it).
  async function localFile(fileId) {
    await ready;
    const record = forFile(fileId);
    if (record?.state !== 'done') {
      return null;
    }
    return platform.storage.read(`${folder(record.userId)}/${record.name}`);
  }

  // The server's word on a book's progress goes into its download: the place it opens at
  // with no connection, and its card's bar.
  function rememberProgress(bookId, progress) {
    const record = forBook(bookId);
    if (record && progress) {
      const summary = record.summary
        ? { ...record.summary, status: progress.status, progress: progress.status === 'in_progress' ? (progress.positions?.[0]?.totalProgression ?? null) : null }
        : record.summary;
      remember(record.fileId, { progress, summary });
    }
  }

  // The book the reader on this device has open, if any: it keeps that download's place
  // itself, as it reads and when it checks the server.
  let readingBook = null;
  function reading(bookId) {
    readingBook = bookId === null ? null : Number(bookId);
  }

  // This user's progress in downloaded books changed (read on another device, or marked
  // here): the downloads follow, so each opens at the new place with no connection. A
  // server that doesn't answer changes nothing.
  const progressAsks = new Map();
  async function followProgress(bookIds) {
    const owner = userId;
    for (const id of bookIds) {
      const bookId = Number(id);
      if (bookId !== readingBook && forBook(bookId)) {
        const ask = (progressAsks.get(bookId) ?? 0) + 1;
        progressAsks.set(bookId, ask);
        const progress = await getProgress(bookId).catch(() => null);
        if (userId === owner && progressAsks.get(bookId) === ask && bookId !== readingBook) {
          rememberProgress(bookId, progress);
        }
      }
    }
  }

  // The reader opened a downloaded book online: keep what it fetched for next time offline
  // (also the progress queue's changes made offline, and the server's answer to them).
  function remember(fileId, change) {
    const record = forFile(fileId);
    if (record) {
      Object.assign(record, change);
      save(record).catch(() => {});
      touch();
    }
  }

  return { supported, records, list, downloadedBooks, buttonState, progressOf, usage, refreshCards, plan, planMany, downloadMany, start, stop, whenReady, download, remove, removeAll, retry, check, forFile, forBook, localFile, remember, rememberProgress, reading };
});
