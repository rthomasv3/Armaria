import { apiGet, apiGetText } from './client.js';

// Admin only. GET /api/logs/v1 -> { files: [{ name, sizeBytes, modifiedAt }] }, newest first.
export async function listLogFiles() {
  const body = await apiGet('/api/logs/v1');
  return body.files;
}

// Admin only. One day's log as plain text.
export function getLogFile(name) {
  return apiGetText(`/api/logs/v1/${encodeURIComponent(name)}`);
}
