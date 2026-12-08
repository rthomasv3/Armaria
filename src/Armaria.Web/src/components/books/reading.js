// Reading state in the browsing pages: the actions
// (Mark as finished, Start Over, Mark as unread), what a card's cover bar shows, and how
// "last read" and dates are worded. Every action tells this page's subscribers at once
// (a local progress hint), so cards, rows and the book page update without waiting for
// the server's batched hint. On a downloaded book they work offline too, through the
// progress queue (stores/progressQueue.js).
import { setStatus, startOver } from '@/api/progress.js';
import { durationText } from '@/reader/readingSpeed.js';
import { useLiveStore } from '@/stores/live.js';
import { unreachable, useProgressQueueStore } from '@/stores/progressQueue.js';
import { useDownloadsStore } from '@/stores/downloads.js';

function changed(bookId) {
  useLiveStore().notify({ type: 'progress', bookIds: [Number(bookId)] });
}

// Online, straight to the server. A downloaded book's change made when the server can't be
// reached waits in the progress queue instead, already shown on the device; for any other
// book it fails as before.
async function act(bookId, online, queued) {
  try {
    const progress = await online();
    changed(bookId);
    return progress;
  } catch (error) {
    if (!unreachable(error) || useDownloadsStore().forBook(bookId)?.state !== 'done') {
      throw error;
    }
    return queued(useProgressQueueStore());
  }
}

// Each resolves with the book's progress (api/progress.js' shape).
export function markFinished(bookId) {
  return act(bookId, () => setStatus(bookId, 'finished'), (queue) => queue.setStatus(bookId, 'finished'));
}

export function markUnread(bookId) {
  return act(bookId, () => setStatus(bookId, 'unread'), (queue) => queue.setStatus(bookId, 'unread'));
}

// editionId null: the edition read most recently.
export function startBookOver(bookId, editionId = null) {
  return act(bookId, () => startOver(bookId, editionId), (queue) => queue.startOver(bookId, editionId));
}

// A book summary's cover bar: { progress, finished } for BookCard / BookCover.
export function coverBar(book) {
  return {
    progress: book.status === 'in_progress' ? (book.progress ?? null) : null,
    finished: book.status === 'finished',
  };
}

// Mark as unread forgets a place, so it asks first; a book that was never opened has
// none to lose.
export function hasPlace(status) {
  return status === 'in_progress' || status === 'finished';
}

const relative = new Intl.RelativeTimeFormat(undefined, { numeric: 'auto' });
const sameYear = new Intl.DateTimeFormat(undefined, { month: 'long', day: 'numeric' });
const otherYear = new Intl.DateTimeFormat(undefined, { month: 'long', day: 'numeric', year: 'numeric' });

// "March 3" this year, "March 3, 2025" before.
export function dateText(ms) {
  const date = new Date(ms);
  return (date.getFullYear() === new Date().getFullYear() ? sameYear : otherYear).format(date);
}

// "today", "yesterday", then a date: for times that are only kept to the day (a device's
// last use moves at most once a day).
export function dayText(ms, now = Date.now()) {
  const startOfToday = new Date(now).setHours(0, 0, 0, 0);
  if (ms >= startOfToday) {
    return 'today';
  }
  return ms >= startOfToday - 86400000 ? 'yesterday' : dateText(ms);
}

// "just now", "5 minutes ago", "2 hours ago", "yesterday", "3 days ago", then a date.
export function whenText(ms, now = Date.now()) {
  const minutes = Math.round((now - ms) / 60000);
  if (minutes < 1) {
    return 'just now';
  }
  if (minutes < 60) {
    return relative.format(-minutes, 'minute');
  }
  const startOfToday = new Date(now).setHours(0, 0, 0, 0);
  if (ms >= startOfToday) {
    return relative.format(-Math.round(minutes / 60), 'hour');
  }
  const days = Math.ceil((startOfToday - ms) / 86400000);
  return days < 7 ? relative.format(-days, 'day') : dateText(ms);
}

// "Last read yesterday on Kobo" (no device once it's been removed).
export function lastReadText(position) {
  const on = position.device ? ` on ${position.device}` : '';
  return `Last read ${whenText(position.readAt)}${on}`;
}

// "3 h 10 min left": time left in the book at the reader's speed (the server works it out),
// or null until the file has been opened in the web reader.
export function timeLeftText(position) {
  const minutes = position?.minutesLeft;
  return minutes === null || minutes === undefined ? null : `${durationText(minutes)} left`;
}

// "34%" (rounded down, so 100% means the end), or null before there is one.
export function percentText(fraction) {
  return fraction === null || fraction === undefined ? null : `${Math.floor(fraction * 100)}%`;
}
