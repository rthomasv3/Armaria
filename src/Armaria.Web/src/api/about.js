import { apiGet, apiGetText } from './client.js';

// GET /api/about/v1 -> { version }
export function getAbout() {
  return apiGet('/api/about/v1');
}

// GET /api/about/v1/notices -> THIRD-PARTY-NOTICES.txt as plain text
export function getNotices() {
  return apiGetText('/api/about/v1/notices');
}
