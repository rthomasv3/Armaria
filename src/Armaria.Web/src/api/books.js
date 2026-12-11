import { apiDelete, apiGet, apiPost, apiPut, noLimit } from './client.js';

// Browsing. `params` is the listing's scope, filters and order, all optional:
//   libraryId | authorId | seriesId, q, genre, tag, sort, order, group
// Empty values are left out of the query string.
function queryString(params) {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== null && value !== undefined && value !== '') {
      search.set(key, String(value));
    }
  }
  const text = search.toString();
  return text ? `?${text}` : '';
}

// GET /api/books/v1 -> { total, books: [{ id, title, coverUrl, coverWidth, coverHeight,
// authors, series: [{ id, name, position }], missing, groupKey, status ('unread' |
// 'in_progress' | 'finished'), progress (0-1 through the edition read last, or null) }] }. `total` comes with
// offset 0 only (null otherwise). Grouped, rows are (group, book) pairs in group order.
export function listBooks(params, offset, limit) {
  return apiGet(`/api/books/v1${queryString({ ...params, offset, limit })}`);
}

// GET /api/books/v1?ids=3,17,42 -> { total, books } (listBooks' book shape): just these
// books, in this order, leaving out any this user can't see or whose files are all
// missing. At most 500.
export function listBooksByIds(ids) {
  return apiGet(`/api/books/v1?ids=${ids.join(',')}`);
}

// GET /api/books/v1/groups -> { total, groups: [{ key, id, name, count }] }, in the same
// order as listBooks' rows. The last group (key "none", no id or name) holds the rest.
export function listBookGroups(params) {
  return apiGet(`/api/books/v1/groups${queryString(params)}`);
}

// GET /api/books/v1/{id} -> { id, libraryId, title, sortTitle, subtitle, description,
// contributors: [{ id, name, sortName, role }], series: [{ id, name, position }], genres,
// tags, editions: [{ id, name, publisher, publishedYear, isbn, language,
// pageCount, coverUrl, coverWidth, coverHeight, lookupState, openLibraryKey,
// files: [{ id, format, sizeBytes, missing }] }], updatedAt }. 404 when it can't be seen.
export function getBook(id) {
  return apiGet(`/api/books/v1/${id}`);
}

// Where a file of a book downloads from.
export function fileDownloadUrl(bookId, fileId) {
  return `/api/books/v1/${bookId}/files/${fileId}/download`;
}

// GET /api/authors/v1/{id} -> { id, name, bookCount } (every library the user can see).
export function getAuthor(id) {
  return apiGet(`/api/authors/v1/${id}`);
}

// GET /api/series/v1/{id} -> { id, name, bookCount, authors: [{ id, name }] }.
export function getSeries(id) {
  return apiGet(`/api/series/v1/${id}`);
}

// GET /api/books/v1/discover?limit= -> { total, books } (listBooks' book shape): random
// books the user hasn't started or finished, from every library; different every call.
export function discoverBooks(limit) {
  return apiGet(`/api/books/v1/discover?limit=${limit}`);
}

// Home's reading rows, listBooks' book shape, at most `limit` (1 to 100):
//   GET /api/books/v1/continue-reading  in progress, read most recently first
//   GET /api/books/v1/next-in-series    the next unread book of each series with a
//                                       finished one, the most recent finish first
//   GET /api/books/v1/read-again        finished, finished longest ago first
export function continueReading(limit) {
  return apiGet(`/api/books/v1/continue-reading?limit=${limit}`);
}

export function nextInSeries(limit) {
  return apiGet(`/api/books/v1/next-in-series?limit=${limit}`);
}

export function readAgain(limit) {
  return apiGet(`/api/books/v1/read-again?limit=${limit}`);
}

// Editing. Every call that changes something returns the book (getBook's shape).

// PUT /api/books/v1/{id}: replaces the book's metadata. { title, sortTitle (empty =
// from the title), subtitle, description, contributors: [{ name, role }], series:
// [{ name, position }], genres, tags }.
export function updateBook(id, metadata) {
  return apiPut(`/api/books/v1/${id}`, metadata);
}

// PUT /api/books/v1/{id}/editions/{editionId}: { publisher, publishedYear, isbn,
// language, pageCount }. A changed ISBN starts the automatic lookup over.
export function updateEdition(id, editionId, metadata) {
  return apiPut(`/api/books/v1/${id}/editions/${editionId}`, metadata);
}

// GET /api/books/v1/{id}/identify -> { candidates: [{ source, editionKey, title, subtitle,
// authors, publishedYear, publisher, isbn, coverPreviewUrl }] }. An ISBN wins over the
// title and author.
export function searchCandidates(id, { title, author, isbn }) {
  return apiGet(`/api/books/v1/${id}/identify${queryString({ title, author, isbn })}`, { timeout: noLimit });
}

// POST /api/books/v1/{id}/identify: applies a candidate to the edition.
export function identify(id, editionId, editionKey, replaceCover) {
  return apiPost(`/api/books/v1/${id}/identify`, { editionId, editionKey, replaceCover }, { timeout: noLimit });
}

// POST /api/books/v1/{id}/refresh: fetches the edition's matched record (or ISBN) again.
export function refresh(id, editionId, replaceCover) {
  return apiPost(`/api/books/v1/${id}/refresh`, { editionId, replaceCover }, { timeout: noLimit });
}

const editionPath = (id, editionId) => `/api/books/v1/${id}/editions/${editionId}`;

// GET .../covers -> { currentCoverUrl, currentSource (embedded / online / upload / null),
// embeddedCoverUrl, openLibrary: [{ coverId, fromEdition, previewUrl }],
// openLibraryUnavailable }.
export function listCovers(id, editionId) {
  return apiGet(`${editionPath(id, editionId)}/covers`, { timeout: noLimit });
}

// PUT .../cover: source "embedded", or "openlibrary" with a coverId from listCovers.
export function setCover(id, editionId, source, coverId) {
  return apiPut(`${editionPath(id, editionId)}/cover`, { source, coverId }, { timeout: noLimit });
}

// POST .../cover: the image itself (JPEG, PNG or WebP, up to 20 MB).
export function uploadCover(id, editionId, file) {
  return apiPost(`${editionPath(id, editionId)}/cover`, file, { timeout: noLimit });
}

// DELETE .../cover: back to the title placeholder.
export function removeCover(id, editionId) {
  return apiDelete(`${editionPath(id, editionId)}/cover`);
}

// The largest cover upload the server takes.
export const maxCoverBytes = 20 * 1024 * 1024;
