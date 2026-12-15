import { defineStore } from 'pinia';
import { platform } from '@/platform/index.js';
import { useSessionStore } from './session.js';

// The live-updates connection: one WebSocket while someone's signed in, carrying hints
// that say what changed (never the data), so a page fetches it again. Hints:
//   { type: 'scan', libraryId }                 a library's scan state changed (admins)
//   { type: 'books', added, updated, removed }  book ids (only ones this user can see)
//   { type: 'libraries' }                       a library was added, edited or removed
//   { type: 'progress', bookIds, devices }      this user's position or status changed;
//                                               `devices` ({ bookId: [deviceId] }) names, for
//                                               a book whose only changes were place saves,
//                                               the devices they came from (ownChange below)
//   { type: 'reconnected' }                     anything may have changed: fetch it all
// One more comes from the server: { type: 'account' } (an admin renamed this user, or
// changed their role, whether they can upload or which libraries they see). It's handled
// here: who's signed in is fetched again, and since what they can see may have changed,
// subscribers get 'reconnected' (held like any hint while the page is hidden). The
// 'account' hint itself is passed on at once, hidden or not, for what shouldn't wait for
// the page to be looked at (downloads from a library that was taken away are removed).
// A dropped connection fetches who's signed in again too, since the server closes a
// user's connections when it ends their sessions (deleted, or their password reset): a
// session that's gone signs out at once.
// A dropped connection retries with a growing wait; after it reconnects, subscribers get
// 'reconnected'. While the page is hidden (a background tab, the app not in front) hints
// are held and merged, then delivered together when it's visible again; past heldLimit
// held ids (books and progress together) that becomes one 'reconnected'. Pages don't need
// to know.
//   useLiveHints((hint) => { ... })  (composables/useLiveHints.js) in a component, or
//   const stop = live.subscribe((hint) => { ... });  // call stop() when done
//   live.notify(hint)  a change made here, heard at once
const heldLimit = 500;

export const useLiveStore = defineStore('live', () => {
  const session = useSessionStore();
  const listeners = new Set();
  let socket = null;
  let wanted = false;
  let retryTimer = 0;
  let failures = 0;
  let connectedBefore = false;
  let held = null;

  function emit(hint) {
    for (const listener of listeners) {
      listener(hint);
    }
  }

  // A book is in one list at a time, as on the server: added then changed is still
  // added; removed is removed, whatever came before.
  function holdBooks(books, hint) {
    for (const id of hint.added ?? []) {
      books.removed.delete(id);
      books.updated.delete(id);
      books.added.add(id);
    }
    for (const id of hint.updated ?? []) {
      if (!books.added.has(id) && !books.removed.has(id)) {
        books.updated.add(id);
      }
    }
    for (const id of hint.removed ?? []) {
      books.added.delete(id);
      books.updated.delete(id);
      books.removed.add(id);
    }
  }

  function hold(hint) {
    held ??= {
      reconnected: false,
      libraries: false,
      scans: new Set(),
      books: { added: new Set(), updated: new Set(), removed: new Set() },
      // Book id -> the devices its place saves came from, or null once anything else
      // changed it too.
      progress: new Map(),
    };
    if (hint.type === 'reconnected') {
      held.reconnected = true;
    } else if (hint.type === 'libraries') {
      held.libraries = true;
    } else if (hint.type === 'scan') {
      held.scans.add(hint.libraryId);
    } else if (hint.type === 'books') {
      holdBooks(held.books, hint);
    } else if (hint.type === 'progress') {
      for (const id of hint.bookIds ?? []) {
        const named = hint.devices?.[id];
        const devices = held.progress.has(id) ? held.progress.get(id) : new Set();
        held.progress.set(id, named && devices ? new Set([...devices, ...named]) : null);
      }
    }
    const { added, updated, removed } = held.books;
    if (added.size + updated.size + removed.size + held.progress.size > heldLimit) {
      held.reconnected = true;
    }
  }

  function deliver(hint) {
    if (document.visibilityState === 'hidden') {
      hold(hint);
    } else {
      emit(hint);
    }
  }

  // Back in view: what was held, as few hints as it takes.
  function release() {
    const hints = held;
    held = null;
    if (!hints || document.visibilityState === 'hidden') {
      held = hints;
      return;
    }
    if (hints.reconnected) {
      emit({ type: 'reconnected' });
      return;
    }
    if (hints.libraries) {
      emit({ type: 'libraries' });
    }
    const { added, updated, removed } = hints.books;
    if (added.size + updated.size + removed.size > 0) {
      emit({ type: 'books', added: [...added], updated: [...updated], removed: [...removed] });
    }
    if (hints.progress.size > 0) {
      const devices = {};
      for (const [id, named] of hints.progress) {
        if (named) {
          devices[id] = [...named];
        }
      }
      emit({ type: 'progress', bookIds: [...hints.progress.keys()], devices });
    }
    for (const libraryId of hints.scans) {
      emit({ type: 'scan', libraryId });
    }
  }

  function connect() {
    socket = platform.openSocket('/api/live/v1');
    socket.addEventListener('open', () => {
      failures = 0;
      // Started offline (as the remembered user): the server answers at last, so check the
      // session for real, and pages that couldn't load fetch again.
      const startedOffline = session.offline;
      if (startedOffline) {
        session.refresh();
      }
      if (connectedBefore || startedOffline) {
        deliver({ type: 'reconnected' });
      }
      connectedBefore = true;
    });
    socket.addEventListener('message', (event) => {
      let hint = null;
      try {
        hint = JSON.parse(event.data);
      } catch {
        // Not a hint we understand.
      }
      if (hint?.type === 'account') {
        session.refresh();
        emit(hint);
        deliver({ type: 'reconnected' });
      } else if (hint?.type) {
        deliver(hint);
      }
    });
    socket.addEventListener('close', () => {
      socket = null;
      if (wanted) {
        session.refresh();
        const wait = Math.min(30, 2 ** failures) * 1000;
        failures++;
        retryTimer = setTimeout(connect, wait);
      }
    });
  }

  // The network is back: try now rather than at the end of the current wait (up to 30 s).
  function retryNow() {
    if (wanted && !socket) {
      clearTimeout(retryTimer);
      connect();
    }
  }

  // While signed in (App.vue starts and stops it).
  function start() {
    if (!wanted) {
      wanted = true;
      document.addEventListener('visibilitychange', release);
      window.addEventListener('online', retryNow);
      connect();
    }
  }

  function stop() {
    wanted = false;
    clearTimeout(retryTimer);
    document.removeEventListener('visibilitychange', release);
    window.removeEventListener('online', retryNow);
    connectedBefore = false;
    held = null;
    socket?.close();
    socket = null;
  }

  function subscribe(listener) {
    listeners.add(listener);
    return () => listeners.delete(listener);
  }

  // A change made on this page (Mark as finished from a card): subscribers hear the same
  // hint at once instead of after the server's batch (which still follows).
  function notify(hint) {
    emit(hint);
  }

  // Whether a progress hint's changes to a book were all place saves from this device (a
  // reader open on it made them, or its queue of offline reading). The server's answer to
  // each of those saves already said where the book stands.
  function ownChange(hint, bookId) {
    const devices = hint.devices?.[bookId];
    const own = session.session?.device?.id;
    return own != null && devices?.length > 0 && devices.every((id) => id === own);
  }

  return { start, stop, subscribe, notify, ownChange };
});
