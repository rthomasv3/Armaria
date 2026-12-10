import { apiGet, apiPost } from './client.js';
import { getDefaultDeviceName, getInstallId } from './device.js';

// GET /api/setup/v1 -> { required }. `timeout` (ms): see apiGet.
export async function isSetupRequired({ timeout = 0 } = {}) {
  const body = await apiGet('/api/setup/v1', { timeout });
  return body.required;
}

// POST /api/setup/v1 -> the new admin's session (and the session cookie).
export function completeSetup(setupCode, username, password) {
  return apiPost('/api/setup/v1', {
    setupCode,
    username,
    password,
    installId: getInstallId(),
    deviceName: getDefaultDeviceName(),
  });
}
