import { defineStore } from 'pinia';
import { shallowRef } from 'vue';
import { addBookmark, listBookmarks, removeBookmark } from '@/api/bookmarks.js';
import { ApiError } from '@/api/client.js';
import { getProgress, savePosition, setStatus, startOver } from '@/api/progress.js';
import { reportError } from '@/errorReports.js';
import { deleteQueued, listQueued, putQueued } from '@/offline/records.js';
import { useDownloadsStore } from './downloads.js';
import { useLiveStore } from './live.js';

// Reading changes made while the server couldn't be reached, kept on the device
// (IndexedDB, offline/records.js) and sent through the usual
// calls once it answers again: on starting, when the live connection comes back or the
// browser goes online, and before Sign out. Progress writes carry when they happened and
// when they're sent, both by this device's clock, so the server can correct them by its
// own and let newer reading elsewhere win; anything it refuses (stale, or the book gone) is
// dropped quietly. An item:
//   key, userId, kind, bookId, at (Unix ms, this device's clock), and by kind:
//   'position'         editionId, position { fileId, resourceIndex, progression, anchorKind,
//                      anchor }: the latest place per book and edition
//   'finished', 'unread'   one of each per book, the latest
//   'start-over'       editionId (null: the one read last), the latest per book
//   'bookmark-add'     fileId, bookmark (with its temporary id, under 0, and createdAt)
//   'bookmark-remove'  fileId, id (a stored bookmark's)
// A downloaded book's record (stores/downloads.js) takes each change at once, so it opens
// at the new place and its card's bar moves while offline.
//   position(...), setStatus(...), startOver(...)   queue one
//   keep(...)   a place the reader is sending: only the downloaded book's record takes it
//   addBookmark(...), removeBookmark(...), bookmarksOf(fileId)
//   flush()   sends what's waiting, oldest first; true once nothing is
//   unreachable(error)   whether a failed call never reached the server (so it queues)
export function unreachable(error) {
  return error instanceof TypeError || error?.unreachable === true;
}

export const useProgressQueueStore = defineStore('progressQueue', () => {
  // key -> item, for the signed-in user.
  const items = shallowRef(new Map());
  let userId = null;
  let ready = Promise.resolve();
  let flushing = null;
  let stopListening = null;

  function start(id) {
    if (userId === id) {
      return;
    }
    stop();
    userId = id;
    ready = load(id).catch(() => {});
  }

  async function load(id) {
    let found = [];
    try {
      found = await listQueued(id);
    } catch {
      // No IndexedDB (a private window): nothing can wait, and nothing is waiting.
    }
    if (userId !== id) {
      return;
    }
    items.value = new Map(found.map((item) => [item.key, item]));
    stopListening = useLiveStore().subscribe((hint) => hint.type === 'reconnected' && flush());
    window.addEventListener('online', flush);
    flush();
  }

  function stop() {
    stopListening?.();
    stopListening = null;
    window.removeEventListener('online', flush);
    userId = null;
    items.value = new Map();
  }

  async function put(item) {
    await ready;
    if (!userId) {
      return;
    }
    const full = { ...item, userId, key: `${userId}:${item.kind}:${item.slot}` };
    delete full.slot;
    const next = new Map(items.value);
    next.set(full.key, full);
    items.value = next;
    await putQueued(full).catch(() => {});
  }

  async function drop(key) {
    const next = new Map(items.value);
    next.delete(key);
    items.value = next;
    await deleteQueued(key).catch(() => {});
  }

  // --- Queueing (each applied to a downloaded book's record at once) ---

  // A place the reader couldn't send; `fraction` (the reader's own percentage) only moves
  // the downloaded card's bar until the server's comes back.
  async function position(bookId, editionId, place, at, { fraction = null } = {}) {
    const { fileId, resourceIndex, progression, anchorKind, anchor } = place;
    bookId = Number(bookId);
    await put({
      kind: 'position',
      slot: `${bookId}:${editionId}`,
      bookId,
      editionId,
      position: { fileId, resourceIndex, progression, anchorKind, anchor },
      at,
    });
    return keep(bookId, editionId, place, at, { fraction, announce: true });
  }

  // A place the reader read, put into the downloaded book's record so it opens there
  // with no connection: every place as it's sent (nothing waits in the queue for those),
  // and the ones that couldn't be sent. `announce`: pages hear of it (a local hint).
  function keep(bookId, editionId, place, at, { fraction = null, announce = false } = {}) {
    const { fileId, resourceIndex, progression, anchorKind, anchor } = place;
    return local(
      Number(bookId),
      (progress, summary) => {
        const kept = progress.positions.find((p) => p.editionId === editionId);
        const total = fraction ?? kept?.totalProgression ?? null;
        const mine = { ...kept, editionId, fileId, resourceIndex, progression, anchorKind, anchor, totalProgression: total, readAt: at, device: null };
        progress.positions = [mine, ...progress.positions.filter((p) => p.editionId !== editionId)];
        if (progress.status !== 'finished') {
          progress.status = 'in_progress';
          progress.startedAt ??= at;
          if (summary) {
            summary.status = 'in_progress';
            summary.progress = total;
          }
        }
      },
      { announce },
    );
  }

  // Mark as finished / unread; resolves with the record's progress afterwards.
  async function status(bookId, value, at = Date.now()) {
    bookId = Number(bookId);
    await put({ kind: value, slot: bookId, bookId, at });
    return local(bookId, (progress, summary) => {
      if (value === 'finished') {
        if (progress.status !== 'finished') {
          progress.finishedAt = at;
        }
        progress.status = 'finished';
      } else {
        Object.assign(progress, { status: 'unread', startedAt: null, finishedAt: null, positions: [] });
      }
      if (summary) {
        summary.status = value;
        summary.progress = null;
      }
    });
  }

  async function again(bookId, editionId, at = Date.now()) {
    bookId = Number(bookId);
    await put({ kind: 'start-over', slot: bookId, bookId, editionId, at });
    return local(bookId, (progress, summary, record) => {
      const edition = editionId ?? progress.positions[0]?.editionId ?? record.editionId;
      const fileId = progress.positions.find((p) => p.editionId === edition)?.fileId ?? record.fileId;
      const start = { editionId: edition, fileId, resourceIndex: 0, progression: 0, anchorKind: 'none', anchor: null, totalProgression: 0, readAt: at, device: null };
      Object.assign(progress, {
        status: 'in_progress',
        startedAt: at,
        finishedAt: null,
        positions: [start, ...progress.positions.filter((p) => p.editionId !== edition)],
      });
      if (summary) {
        summary.status = 'in_progress';
        summary.progress = 0;
      }
    });
  }

  // A downloaded book's progress (and card) changed in place; its progress, or null when it
  // isn't downloaded.
  function local(bookId, change, { announce = true } = {}) {
    const downloads = useDownloadsStore();
    const record = downloads.forBook(bookId);
    if (!record?.progress) {
      return null;
    }
    const progress = structuredClone(record.progress);
    const summary = record.summary ? { ...record.summary } : null;
    change(progress, summary, record);
    downloads.remember(record.fileId, { progress, summary });
    if (announce) {
      useLiveStore().notify({ type: 'progress', bookIds: [bookId] });
    }
    return progress;
  }

  // A bookmark the reader couldn't save (its temporary id under 0).
  async function bookmarkAdded(bookId, fileId, bookmark) {
    await put({ kind: 'bookmark-add', slot: `${fileId}:${bookmark.id}`, bookId: Number(bookId), fileId, bookmark, at: Date.now() });
  }

  // One removed: a queued add just goes; a stored one is removed once the server answers.
  async function bookmarkRemoved(bookId, fileId, id) {
    if (id < 0) {
      await ready;
      await drop(`${userId}:bookmark-add:${fileId}:${id}`);
    } else {
      await put({ kind: 'bookmark-remove', slot: `${fileId}:${id}`, bookId: Number(bookId), fileId, id, at: Date.now() });
    }
  }

  // The file's bookmark changes still waiting: { added: [bookmarks], removed: Set(ids) }.
  function bookmarksOf(fileId) {
    const mine = [...items.value.values()].filter((i) => i.fileId === Number(fileId));
    return {
      added: mine.filter((i) => i.kind === 'bookmark-add').map((i) => i.bookmark),
      removed: new Set(mine.filter((i) => i.kind === 'bookmark-remove').map((i) => i.id)),
    };
  }

  // --- Sending ---

  function send(item, sentAt) {
    const time = { at: item.at, sentAt };
    switch (item.kind) {
      case 'position':
        return savePosition(item.bookId, item.editionId, { ...item.position, ...time });
      case 'finished':
      case 'unread':
        return setStatus(item.bookId, item.kind, time);
      case 'start-over':
        return startOver(item.bookId, item.editionId, time);
      case 'bookmark-add': {
        const { resourceIndex, progression, anchorKind, anchor, snippet } = item.bookmark;
        return addBookmark(item.bookId, item.fileId, { resourceIndex, progression, anchorKind, anchor, snippet });
      }
      default:
        return removeBookmark(item.bookId, item.fileId, item.id);
    }
  }

  // Sends everything waiting, oldest first, one at a time. Stops at the first that doesn't
  // reach the server (the rest wait for the next try). Resolves true once nothing's waiting.
  function flush() {
    flushing ??= run().finally(() => (flushing = null));
    return flushing;
  }

  async function run() {
    await ready;
    const id = userId;
    const books = new Set();
    const files = new Map();
    try {
      for (const item of [...items.value.values()].sort((a, b) => a.at - b.at)) {
        if (userId !== id) {
          return false;
        }
        try {
          await send(item, Date.now());
        } catch (error) {
          // Refused (stale, gone, or never valid): it will never be taken, so it goes.
          const refused = error instanceof ApiError && error.status >= 400 && error.status < 500;
          if (!refused) {
            return false;
          }
          if (error.status !== 409 && error.status !== 404) {
            console.error('A queued reading change was refused and dropped', item, error);
            reportError(error, 'A queued reading change was refused and dropped');
          }
        }
        // A newer change in its place while this one was out stays to be sent.
        if (items.value.get(item.key) === item) {
          await drop(item.key);
        }
        books.add(item.bookId);
        if (item.fileId) {
          files.set(item.fileId, item.bookId);
        }
      }
      return items.value.size === 0;
    } finally {
      if (books.size && userId === id) {
        await settled(books, files);
      }
    }
  }

  // After sending: the server's word on each book (and bookmark list) goes into its
  // download, and the pages showing them hear about it.
  async function settled(books, files) {
    const downloads = useDownloadsStore();
    for (const bookId of books) {
      const record = downloads.forBook(bookId);
      if (record) {
        const progress = await getProgress(bookId).catch(() => null);
        if (progress) {
          downloads.remember(record.fileId, { progress });
        }
      }
    }
    for (const [fileId, bookId] of files) {
      if (downloads.forFile(fileId)) {
        const list = await listBookmarks(bookId, fileId).catch(() => null);
        if (list) {
          downloads.remember(fileId, { bookmarks: list.bookmarks });
        }
      }
    }
    useLiveStore().notify({ type: 'progress', bookIds: [...books] });
    if (files.size) {
      useLiveStore().notify({ type: 'bookmarks', fileIds: [...files.keys()] });
    }
  }

  // Sign out: everything waiting goes first; true when it all did.
  async function flushForSignOut() {
    await flushing;
    return flush();
  }

  // After Sign out: anything of that user's still on the device goes (flushForSignOut
  // sent what it could).
  async function removeAll(id) {
    const found = await listQueued(id).catch(() => []);
    for (const item of found) {
      await deleteQueued(item.key).catch(() => {});
    }
    if (userId === id) {
      items.value = new Map();
    }
  }

  return {
    items,
    start,
    stop,
    position,
    keep,
    setStatus: status,
    startOver: again,
    addBookmark: bookmarkAdded,
    removeBookmark: bookmarkRemoved,
    bookmarksOf,
    flush,
    flushForSignOut,
    removeAll,
  };
});
