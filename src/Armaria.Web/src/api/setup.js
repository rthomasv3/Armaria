import { apiGet, apiPost } from './client.js';
import { getDefaultDeviceName, getInstallId } from './device.js';

// GET /api/setup/v1 -> { required }
export async function isSetupRequired() {
  const body = await apiGet('/api/setup/v1');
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
