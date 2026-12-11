import { apiDelete, apiGet, apiPost, apiPut, noLimit } from './client.js';

// GET /api/libraries/v1 -> { libraries: [{ id, name, type, bookCount, coverUrls }] }
export async function listLibraries() {
  const body = await apiGet('/api/libraries/v1');
  return body.libraries;
}

// Admin only. POST /api/libraries/v1 -> { id, name, type, rootPath, createdAt }
export function createLibrary(name, rootPath, type) {
  return apiPost('/api/libraries/v1', { name, rootPath, type });
}

// Admin only. GET /api/libraries/v1/{id} -> { id, name, type, rootPath, createdAt }
export function getLibrary(id) {
  return apiGet(`/api/libraries/v1/${id}`);
}

// Admin only. PUT /api/libraries/v1/{id}: name and root path (the type is fixed).
export function updateLibrary(id, name, rootPath) {
  return apiPut(`/api/libraries/v1/${id}`, { name, rootPath });
}

// Admin only. GET /api/libraries/v1/{id}/scan -> { state: idle | queued | scanning,
// lastScan: null | { startedAt, finishedAt, result, added, changed, moved, regrouped,
// nowMissing, returned, removedBooks, removedMissing, problems } }. lastScan is kept in
// memory (null after a restart).
export function getScanStatus(id) {
  return apiGet(`/api/libraries/v1/${id}/scan`);
}

// Admin only. POST /api/libraries/v1/{id}/scan: the Scan button (202, the same body).
// `force` (?force=true) is Force scan: an empty folder is taken as it is, so every book is
// marked missing, where a scan otherwise skips it as a share that isn't mounted.
export function startScan(id, { force = false } = {}) {
  return apiPost(`/api/libraries/v1/${id}/scan${force ? '?force=true' : ''}`);
}

// Admin only. GET /api/libraries/v1/folders?path= -> { path, parent (null at the top),
// folders: [{ name, path }] }. No path: /library, or / when that doesn't exist.
export function listFolders(path) {
  return apiGet(`/api/libraries/v1/folders${path ? `?path=${encodeURIComponent(path)}` : ''}`);
}

// Admin only. Removes the library from Armaria; files on disk are untouched. No time limit:
// forgetting a big library's books takes the server a while.
export function deleteLibrary(id) {
  return apiDelete(`/api/libraries/v1/${id}`, { timeout: noLimit });
}

// GET /api/libraries/v1/{id}/facets -> { genres: [{ name, count }], tags: [{ name, count }] }
export function getLibraryFacets(id) {
  return apiGet(`/api/libraries/v1/${id}/facets`);
}
