import { apiPost } from './client.js';

// POST /api/client-errors/v1: one of the web app's own errors, for the server's log.
// { message, stack, source, page, version, screen, installed, at }.
export function sendErrorReport(report) {
  return apiPost('/api/client-errors/v1', report);
}
