import { apiDelete, apiGet, apiPost, apiPut } from './client.js';

// Your own devices (Settings -> Devices).
// Device: { id, name, type: 'app' | 'ereader', createdAt, lastUsedAt (null: never; moves at
// most once a day), current (this device), signedIn }

// GET /api/devices/v1 - this device first, then the most recently used.
export async function listDevices() {
  return (await apiGet('/api/devices/v1')).devices;
}

// PUT /api/devices/v1/{id} - 204; 400 'invalid-device-name'. The name stays when the
// device signs in again.
export function renameDevice(id, name) {
  return apiPut(`/api/devices/v1/${id}`, { name });
}

// DELETE /api/devices/v1/{id} - 204. Signs it out and forgets it with its reading
// settings (its reading history stays). This device's own removal signs you out.
export function removeDevice(id) {
  return apiDelete(`/api/devices/v1/${id}`);
}

// POST /api/devices/v1/ereaders - a new e-reader: { device, password }. The password (four
// lowercase words) is only ever sent this once. 400 'invalid-device-name'.
export function addEReader(name) {
  return apiPost('/api/devices/v1/ereaders', { name });
}

// POST /api/devices/v1/{id}/password - a fresh password for an e-reader: { device, password };
// the old one stops working at once.
export function newDevicePassword(id) {
  return apiPost(`/api/devices/v1/${id}/password`, {});
}
