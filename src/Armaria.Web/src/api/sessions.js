import { answerLimit, ApiError, apiDelete, apiGet, apiPost } from './client.js';
import { getDefaultDeviceName, getInstallId } from './device.js';

// Session: { id, user: { id, username, role }, device: { id, name, type }, expiresAt }

// POST /api/sessions/v1 - sign in; the server sets the session cookie.
export function signIn(username, password) {
  return apiPost('/api/sessions/v1', {
    username,
    password,
    installId: getInstallId(),
    deviceName: getDefaultDeviceName(),
  });
}

// GET /api/sessions/v1/current - null when not signed in. `timeout` (ms): see apiGet.
export async function getCurrentSession({ timeout = answerLimit } = {}) {
  try {
    return await apiGet('/api/sessions/v1/current', { timeout });
  } catch (e) {
    if (e instanceof ApiError && e.status === 401) {
      return null;
    }
    throw e;
  }
}

// DELETE /api/sessions/v1/current - sign out.
export function signOut() {
  return apiDelete('/api/sessions/v1/current');
}
