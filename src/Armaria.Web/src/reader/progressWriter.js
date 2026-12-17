// Sends the reader's place to the server:
//   - about 2 s after the last reading action, so a run of page turns is one write
//   - straight away when asked (hidden, Back, the tab closing, before finishing)
//   - one request at a time: the server stamps arrival, so an older place must never
//     land after a newer one; turns during a write send only the latest once it returns
//   - held while the reader checks the server (on open and on coming back)
//   - a failed write keeps the latest place and tries again on the next reading action
//     or when asked (the live connection coming back); one that didn't reach the server
//     also goes to `onUnsent(place, at)` (the progress queue), with when it was read, so
//     it survives the app closing
//   - every place sent also goes to `onSent(place, at)` as it leaves, so a downloaded
//     book's copy on the device has it even when the answer never comes back (the app
//     closing right after a page turn)
//   - a write the server refuses is dropped; refused as not found, `onGone(error)` hears of
//     it too: the book, or this edition or file of it, isn't there any more
// Only reading actions reach record(); opening, restoring and reflowing never do.
import { ApiError } from '@/api/client.js';
import { savePosition } from '@/api/progress.js';
import { reportError } from '@/errorReports.js';
import { unreachable } from '@/stores/progressQueue.js';

const delay = 2000;

// Places are in one file of one edition. onSaved(progress) gets the server's answer
// (getProgress' shape) after each write. extra() adds to each write what's current then
// (the reading clock's text length and speed).
export function createProgressWriter({ bookId, editionId, fileId, onSaved, onSent, onUnsent, onGone, extra }) {
  let pending = null;
  // When the place waiting was read (this device's clock).
  let pendingAt = 0;
  let sending = null;
  let timer = 0;
  let held = true;
  // After the write in flight: send what's waiting straight away, not 2 s later.
  let flushAfter = false;
  // The newest reading this reader knows of in its edition (its own writes included),
  // so its own writes coming back as hints never look like another device's.
  let knownReadAt = 0;

  function send({ keepalive = false } = {}) {
    clearTimeout(timer);
    if (held || !pending) {
      return;
    }
    // The page closing can't wait for the write in flight; that one left first.
    if (sending && !keepalive) {
      flushAfter = true;
      return;
    }
    const position = pending;
    const at = pendingAt;
    pending = null;
    flushAfter = false;
    onSent?.({ fileId, ...position }, at);
    sending = savePosition(bookId, editionId, { fileId, ...position, ...extra?.() }, { keepalive })
      .then((progress) => {
        know(progress);
        onSaved?.(progress);
      })
      .catch((error) => {
        // A 4xx means this place will never be accepted (a bug, or the book went away):
        // drop it. Anything else (offline, the server down) keeps it for the next try.
        const refused = error instanceof ApiError && error.status >= 400 && error.status < 500;
        if (refused) {
          console.error('The reading position was refused and dropped', error);
          // Not found is the book going away while it's open, which the reader handles.
          if (error.status === 404) {
            onGone?.(error);
          } else {
            reportError(error, 'The reading position was refused and dropped');
          }
        } else {
          if (!pending) {
            pending = position;
            pendingAt = at;
          }
          if (unreachable(error)) {
            onUnsent?.({ fileId, ...position }, at);
          }
        }
      })
      .finally(() => {
        sending = null;
        if (flushAfter) {
          send();
        }
      });
  }

  function know(progress) {
    const mine = progress?.positions?.find((p) => p.editionId === editionId);
    if (mine && mine.readAt > knownReadAt) {
      knownReadAt = mine.readAt;
    }
  }

  return {
    // A reading action moved the place: { resourceIndex, progression, anchorKind, anchor }.
    record(position) {
      pending = position;
      pendingAt = Date.now();
      clearTimeout(timer);
      timer = setTimeout(send, delay);
    },
    // Now, not in 2 s. keepalive: the request outlives the page (pagehide).
    flush(options) {
      send(options);
    },
    // Resolves once nothing is waiting or in flight (before marking the book finished).
    async settle() {
      send();
      while (sending) {
        await sending;
      }
    },
    // A place waiting to be sent or being sent: this reader is the one reading.
    get busy() {
      return pending !== null || sending !== null;
    },
    // A place read since the last one sent: the answer to that one is already behind.
    get waiting() {
      return pending !== null;
    },
    hold() {
      held = true;
      clearTimeout(timer);
    },
    // Checked: writes may go. A place recorded meanwhile goes after the usual wait.
    release() {
      held = false;
      if (pending) {
        timer = setTimeout(send, delay);
      }
    },
    // Forget a place recorded while held (another device's reading wins).
    drop() {
      pending = null;
      clearTimeout(timer);
    },
    // What the server said (opening, a re-check): its newest reading in this edition.
    know,
    // The server's place in this edition when it's newer than anything this reader
    // knows of (another device read since), else null.
    newerThanKnown(progress) {
      const theirs = progress?.positions?.find((p) => p.editionId === editionId);
      return theirs && theirs.readAt > knownReadAt ? theirs : null;
    },
    stop() {
      clearTimeout(timer);
    },
  };
}
