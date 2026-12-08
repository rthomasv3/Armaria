import { apiGet, apiPost, apiPut } from './client.js';

// Reading progress. Every call that changes
// something returns the book's progress, getProgress' shape:
//   { status: 'unread' | 'in_progress' | 'finished', startedAt, finishedAt,
//     positions: [{ editionId, fileId, resourceIndex, progression, totalProgression,
//                   anchorKind: 'none' | 'cfi' | 'koreader_xpointer', anchor, readAt,
//                   device, minutesLeft }],
//     readingSpeed: { charsPerMinute, minutes } | null }
// positions: one per edition read, newest first. Times are Unix milliseconds.

const bookPath = (bookId) => `/api/books/v1/${bookId}`;

// GET .../progress. An untouched book is 'unread' with no positions.
export function getProgress(bookId) {
  return apiGet(`${bookPath(bookId)}/progress`);
}

// PUT .../editions/{editionId}/progress: where the reader is now, stamped by the server
// on arrival. position: { fileId, resourceIndex, progression, anchorKind, anchor }, and
// from the reader optionally textLength (the file's characters of text, estimated) and
// readingSpeed ({ charsPerMinute, minutes }); minutesLeft comes back worked out from them.
// keepalive for the last write as the page closes. A place queued offline also sends `at`
// (when it was read) and `sentAt` (now), both by this device's clock: the server corrects
// them by its own and refuses it (409 'stale') when newer reading is saved.
export function savePosition(bookId, editionId, position, { keepalive = false } = {}) {
  return apiPut(`${bookPath(bookId)}/editions/${editionId}/progress`, position, { keepalive });
}

// PUT .../status: 'finished' (Mark as finished, or paging past the end) or 'unread'
// (forgets the place in every edition). time: { at, sentAt } for one queued offline, as
// for savePosition.
export function setStatus(bookId, status, time = null) {
  return apiPut(`${bookPath(bookId)}/status`, { status, ...time });
}

// POST .../start-over: that edition (or the last one read) back to its start. time as for
// setStatus.
export function startOver(bookId, editionId, time = null) {
  return apiPost(`${bookPath(bookId)}/start-over`, { ...(editionId ? { editionId } : {}), ...time });
}

// PUT .../files/{fileId}/resources: a MOBI or AZW3 file's sections (byte sizes in order)
// as the reader splits them, so the server can work out a percentage. The same list
// again is fine; a different one is 409 'resources-differ'.
export function saveResources(bookId, fileId, sizes) {
  return apiPut(`${bookPath(bookId)}/files/${fileId}/resources`, { sizes });
}
