import { apiGet, apiGetText } from './client.js';

// GET /api/about/v1 -> { version }
export function getAbout() {
  return apiGet('/api/about/v1');
}

// Admins only. GET /api/about/v1/update -> { available: null | { version, url } }: a release
// newer than the server's, when its daily check has found one, and the page with its notes.
export function getUpdate() {
  return apiGet('/api/about/v1/update');
}

// GET /api/about/v1/notices -> THIRD-PARTY-NOTICES.txt as plain text
export function getNotices() {
  return apiGetText('/api/about/v1/notices');
}
