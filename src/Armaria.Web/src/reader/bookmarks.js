import { computed, ref, shallowRef } from 'vue';
import { addBookmark, listBookmarks, removeBookmark } from '@/api/bookmarks.js';
import { useDownloadsStore } from '@/stores/downloads.js';
import { unreachable, useProgressQueueStore } from '@/stores/progressQueue.js';
import { toast } from '@/ui/toast.js';

// Bookmarks in the open file: the
// list the Contents panel's Bookmarks tab shows, which of them are in view (the Bookmark
// button filled, the mark in the quiet status) and adding and removing them.
//   load()       fetches the list (on opening, coming back into view, opening the panel)
//   update()     works out again which are in view (after every move)
//   toggle()     the Bookmark button / Ctrl + D: removes the ones in view, else adds one at
//                the start of what's on screen
//   remove(id)   one from the list (Edit)
// Adding and removing show at once and go to the server in the background, one request at
// a time and in order; one the server refuses is undone, with a toast. One that can't reach
// the server waits in the progress queue (stores/progressQueue.js) and stays as it shows:
// the list is always the server's (or a download's kept list) with what's waiting on top. The engine adapter supplies
// the spot (`bookmarkHere()`), which are in view (`bookmarksInView(list)`) and each one's
// chapter and print page (`describeBookmarks(list)`).
export function createBookmarks({ bookId, fileId, getEngine }) {
  // Stored bookmarks (the API's shape), in book order. Ids under 0 are still being saved.
  const items = shallowRef([]);
  // The ids of those in view.
  const here = ref([]);
  // Each bookmark's { heading, headingId, page }, by id (they never change).
  const described = shallowRef(new Map());
  const removing = new Set();
  // Temporary ids of adds on their way to the server.
  const saving = new Set();
  // A bookmark saved since it was added here: the server's id -> its temporary one (its
  // chapter may have been worked out under that).
  const tempOf = new Map();
  // Temporary ids stay unique across openings, since queued adds keep theirs.
  let nextTemp = -Date.now();
  const waiting = useProgressQueueStore();

  // The list with the changes still waiting in the queue on top.
  function withWaiting(list) {
    const { added, removed } = waiting.bookmarksOf(fileId);
    const shown = list.filter((b) => !removed.has(b.id) && !removing.has(b.id));
    const temps = new Set(shown.map((b) => b.id));
    return sorted([...shown, ...added.filter((b) => !temps.has(b.id))]);
  }
  let queue = Promise.resolve();

  const run = (step) => (queue = queue.then(step, step));

  async function load() {
    try {
      const { bookmarks } = await listBookmarks(bookId, fileId);
      // A downloaded file keeps its bookmarks for reading offline.
      useDownloadsStore().remember(fileId, { bookmarks });
      // What's being added or removed here stays as it shows, and so does what's waiting.
      const pending = items.value.filter((b) => saving.has(b.id));
      items.value = withWaiting([...bookmarks, ...pending]);
      update();
      await describe(items.value);
    } catch {
      // Offline or the server down: the list stays as it was; at first, a downloaded file's
      // kept bookmarks.
      const kept = useDownloadsStore().forFile(fileId)?.bookmarks;
      if (!items.value.length) {
        items.value = withWaiting(kept ?? []);
        update();
        await describe(items.value).catch(() => {});
      }
    }
  }

  function update() {
    const engine = getEngine();
    here.value = engine && items.value.length ? engine.bookmarksInView(items.value) : [];
  }

  async function describe(list) {
    const engine = getEngine();
    const missing = list.filter((b) => !described.value.has(b.id) && !described.value.has(tempOf.get(b.id)));
    if (!engine || !missing.length) {
      return;
    }
    const found = await engine.describeBookmarks(missing);
    const next = new Map(described.value);
    found.forEach((value, id) => next.set(id, value));
    described.value = next;
  }

  // Working out the spot takes a moment for a PDF (its page's text): a second press then
  // adds nothing more.
  let finding = false;
  async function toggle() {
    if (here.value.length) {
      [...here.value].forEach(remove);
      return;
    }
    if (finding) {
      return;
    }
    finding = true;
    let spot;
    try {
      spot = await getEngine()?.bookmarkHere();
    } finally {
      finding = false;
    }
    if (!spot) {
      return;
    }
    const temp = { ...spot, id: nextTemp--, fileId, totalProgression: null, createdAt: Date.now() };
    items.value = sorted([...items.value, temp]);
    update();
    describe([temp]);
    saving.add(temp.id);
    run(async () => {
      try {
        const stored = await addBookmark(bookId, fileId, spot);
        tempOf.set(stored.id, temp.id);
        // Removed again while it was being saved: it goes now.
        if (removing.has(temp.id)) {
          removing.delete(temp.id);
          removing.add(stored.id);
          await send(stored.id, () => {});
        } else {
          items.value = items.value.map((b) => (b.id === temp.id ? stored : b));
          update();
        }
      } catch (error) {
        if (unreachable(error)) {
          // Offline: it stays, and is saved once the server answers (removed again
          // meanwhile, it's just forgotten).
          if (removing.has(temp.id)) {
            removing.delete(temp.id);
          } else {
            await waiting.addBookmark(bookId, fileId, temp);
          }
          return;
        }
        removing.delete(temp.id);
        items.value = items.value.filter((b) => b.id !== temp.id);
        update();
        toast('Couldn’t save the bookmark');
      } finally {
        saving.delete(temp.id);
      }
    });
  }

  function remove(id) {
    const bookmark = items.value.find((b) => b.id === id);
    if (!bookmark) {
      return;
    }
    removing.add(id);
    items.value = items.value.filter((b) => b.id !== id);
    update();
    // One waiting in the queue (added offline) is just taken out of it.
    if (id < 0 && waiting.bookmarksOf(fileId).added.some((b) => b.id === id)) {
      removing.delete(id);
      waiting.removeBookmark(bookId, fileId, id);
      return;
    }
    // One still being saved goes once it's saved (toggle's request does it).
    if (saving.has(id)) {
      return;
    }
    run(async () => {
      await send(id, () => {
        items.value = sorted([...items.value, bookmark]);
        update();
      });
    });
  }

  async function send(id, undo) {
    try {
      await removeBookmark(bookId, fileId, id);
    } catch (error) {
      if (unreachable(error)) {
        // Offline: it stays removed here, and is removed on the server once it answers.
        await waiting.removeBookmark(bookId, fileId, id);
      } else if (error?.status !== 404) {
        // Already gone (removed on another device) is what was wanted.
        undo();
        toast('Couldn’t remove the bookmark');
      }
    } finally {
      removing.delete(id);
    }
  }

  // The list as the panel shows it (ui/BookmarkList.vue): the snippet, the chapter, and at
  // the right the print page, else the percentage. A page with no text says which page
  // ("Page 12") or how far in, with nothing at the right.
  const entries = computed(() =>
    items.value.map((b) => {
      const info = described.value.get(b.id) ?? described.value.get(tempOf.get(b.id));
      const percent = Number.isFinite(b.totalProgression) ? `${Math.floor(b.totalProgression * 100)}%` : null;
      const label = info?.page ? `p. ${info.page}` : percent;
      return {
        id: b.id,
        text: b.snippet ?? (info?.page ? `Page ${info.page}` : (percent ?? 'Bookmark')),
        label: b.snippet ? label : null,
        heading: info?.heading ?? null,
        headingId: info?.headingId ?? null,
        bookmark: b,
      };
    }),
  );

  return { items, entries, here, load, update, toggle, remove };
}

// Book order: by place, then the order they were added.
function sorted(list) {
  return [...list].sort((a, b) => a.resourceIndex - b.resourceIndex || a.progression - b.progression || a.createdAt - b.createdAt);
}

// About the first 100 characters of a page's text, on whole words: what a bookmark shows
// in the list. `midWord`: the text starts inside a word (a page that begins mid-word), which
// is left out. Null when there's no text.
export function snippetOf(text, { midWord = false } = {}) {
  let words = (text ?? '').replace(/\s+/g, ' ').trim();
  let lead = '';
  if (midWord && /^\S+\s/.test(words)) {
    words = words.replace(/^\S+\s+/, '');
    lead = '…';
  }
  if (!words) {
    return null;
  }
  if (words.length <= 100) {
    return lead + words;
  }
  const cut = words.slice(0, 101).replace(/\s+\S*$/, '');
  return `${lead}${cut || words.slice(0, 100)}…`;
}
