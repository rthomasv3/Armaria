import { apiDelete, apiGet, apiPost } from './client.js';

// Bookmarks, per file. A bookmark:
//   { id, fileId, resourceIndex, progression, totalProgression,
//     anchorKind: 'none' | 'cfi', anchor, snippet, createdAt }
// totalProgression is the server's (null without a resource index); snippet is null when
// the spot had no text. Times are Unix milliseconds.

const bookmarksPath = (bookId, fileId) => `/api/books/v1/${bookId}/files/${fileId}/bookmarks`;

// GET: { bookmarks: [...] }, in book order.
export function listBookmarks(bookId, fileId) {
  return apiGet(bookmarksPath(bookId, fileId));
}

// POST: { resourceIndex, progression, anchorKind, anchor, snippet }; the stored bookmark
// comes back. A spot that already has one (exactly) gives back that one, so sending an add
// again never makes a second.
export function addBookmark(bookId, fileId, bookmark) {
  return apiPost(bookmarksPath(bookId, fileId), bookmark);
}

// DELETE: 404 when it's already gone.
export function removeBookmark(bookId, fileId, id) {
  return apiDelete(`${bookmarksPath(bookId, fileId)}/${id}`);
}
