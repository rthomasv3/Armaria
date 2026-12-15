// Asking again for what didn't arrive from the server: a part of a PDF, a comic's page. The
// page can't be shown without it, so it's asked for again until it arrives: after 1, 2, 4,
// then every 8 s, and at once when the browser says the connection is back.
//   again(key)      asks for it again; the caller reports the outcome as before
//   changed()       something has now been awaited too long, or no longer is: time to look
//                   at late() again
//
//   failed(key, asked)   it didn't arrive (asked: when it was first asked for, ms; now when
//                        left out); it's asked for again after the next wait
//   arrived(key)         it's here: true when it had failed before
//   drop(key)            it isn't wanted any more
//   late()               the keys awaited for waitingAfter or longer, counted from when
//                        they were first asked for, that have failed at least once
//   size                 how many have failed and not arrived
//   stop()               nothing more is asked for
const waits = [1000, 2000, 4000, 8000];
export const waitingAfter = 3000;

// The server couldn't be reached (an ApiError's `unreachable`), as opposed to its refusing.
export const unreachable = (error) => error instanceof TypeError || error?.unreachable === true;

export function createRetries(again, changed) {
  // key -> { since, tries, timer (the next try, 0 while it's being asked for), lateTimer }
  const held = new Map();
  let stopped = false;

  function failed(key, asked = Date.now()) {
    if (stopped) {
      return;
    }
    let item = held.get(key);
    if (!item) {
      item = { since: asked, tries: 0, timer: 0, lateTimer: setTimeout(changed, Math.max(0, asked + waitingAfter - Date.now())) };
      held.set(key, item);
    }
    clearTimeout(item.timer);
    item.timer = setTimeout(
      () => {
        item.timer = 0;
        again(key);
      },
      waits[Math.min(item.tries++, waits.length - 1)],
    );
  }

  function drop(key) {
    const item = held.get(key);
    if (!item) {
      return false;
    }
    clearTimeout(item.timer);
    clearTimeout(item.lateTimer);
    held.delete(key);
    return true;
  }

  function arrived(key) {
    const was = drop(key);
    if (was) {
      changed();
    }
    return was;
  }

  // The connection is back: the ones waiting for their next try are asked for now.
  function online() {
    for (const [key, item] of held) {
      if (item.timer) {
        clearTimeout(item.timer);
        item.timer = 0;
        again(key);
      }
    }
  }
  window.addEventListener('online', online);

  return {
    failed,
    arrived,
    drop,
    late() {
      const now = Date.now();
      return [...held].filter(([, item]) => now - item.since >= waitingAfter).map(([key]) => key);
    },
    get size() {
      return held.size;
    },
    stop() {
      stopped = true;
      window.removeEventListener('online', online);
      [...held.keys()].forEach(drop);
    },
  };
}
