import { apiDelete, apiGet, apiPost, apiPut, noLimit } from './client.js';

// Adding a file to a library from the app, for users who may upload (`session.canUpload`).
// A file is staged first, inside the library's folder: started, sent in pieces, previewed,
// and then added or cancelled. A device has one upload at a time.
//
// Upload: { id, libraryId, fileName, size, received (where the next piece starts), pieceSize }
// Preview: { format ('epub'...; null when it couldn't be read), cover ({ url, width, height }
//   or null), fields, outcome }
// Fields: { title, authors [name], series [{ name, position }], edition, comicSeries,
//   kind ('volume' | 'chapter' | 'issue' | 'none'), number }: a Books library uses the first
//   three, a Comics library the last three, both the edition.
// Outcome: { kind ('add': ready; 'ask': something is still needed; 'stop': nothing to add),
//   code, title (the line to show), detail, path (where it would be saved), needsEdition,
//   book ({ id, title }: the book it joins, or the one that already has this very file) }

// POST /api/uploads/v1/check - whether files can be added to the library right now, tried
// with a real write: { writable, reason, message (for the person uploading) }. With bookId
// ("Add a file" on a book), also whether that book can take a file: reason 'loose-book'
// when its file isn't in a folder of its own.
export function checkLibrary(libraryId, bookId = null) {
  return apiPost('/api/uploads/v1/check', { libraryId, bookId });
}

// POST /api/uploads/v1 - the new Upload. Problems, each with a message to show:
// 'wrong-format' (not a file this library takes), 'invalid-size' (empty, or over 1 GB),
// 'invalid-file-name', 'library-not-writable'.
export function startUpload(libraryId, fileName, size) {
  return apiPost('/api/uploads/v1', { libraryId, fileName, size });
}

// GET /api/uploads/v1/{id} - the Upload; 404 once it's cancelled, added, or the server restarted.
export function getUpload(id) {
  return apiGet(`/api/uploads/v1/${id}`);
}

// PUT /api/uploads/v1/{id}/content?offset=N - one piece (a Blob of at most pieceSize bytes);
// the Upload, with `received` moved on. A piece that already arrived is fine to send again.
// Problems: 'wrong-offset' (409: ask where it stands with getUpload), 'piece-too-large'.
export function sendPiece(id, offset, piece) {
  return apiPut(`/api/uploads/v1/${id}/content?offset=${offset}`, piece, { timeout: noLimit });
}

// POST /api/uploads/v1/{id}/preview - the Preview, once every piece has arrived. Without
// fields: the file's own details. With them: the outcome for those. `bookId`: the file is
// meant for that book, whose own name is used. The first call reads the whole file.
export function previewUpload(id, { bookId = null, fields = null } = {}) {
  return apiPost(`/api/uploads/v1/${id}/preview`, { bookId, fields }, { timeout: noLimit });
}

// POST /api/uploads/v1/{id}/add - adds it as the preview with the same fields says:
// { bookId, editionId, title, path }. Problems: 'not-addable' and 'name-taken' (preview
// again), 'library-not-writable' (the file is still uploaded; its message says why).
export function addUpload(id, { bookId = null, fields = null } = {}) {
  return apiPost(`/api/uploads/v1/${id}/add`, { bookId, fields }, { timeout: noLimit });
}

// DELETE /api/uploads/v1/{id} - cancels it; the uploaded bytes are deleted.
export function cancelUpload(id) {
  return apiDelete(`/api/uploads/v1/${id}`);
}
