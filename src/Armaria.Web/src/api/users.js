import { apiDelete, apiGet, apiPost, apiPut } from './client.js';

// User: { id, username, role: 'admin' | 'user', canUpload (the admin's switch; an admin may
// upload whatever it says), allLibraries (the admin's switch: sees every library),
// libraryIds (the libraries ticked for them, which count while allLibraries is off; an
// admin sees every library whatever these say), createdAt, lastActiveAt (null: never
// signed in) }

// PUT /api/users/v1/current/password - 204. Ends every other session of the user.
// A wrong current password is a 400 'wrong-password' (never a 401).
export function changePassword(currentPassword, newPassword) {
  return apiPut('/api/users/v1/current/password', { currentPassword, newPassword });
}

// The rest is admins only (Settings -> Users). Problems: 'invalid-username',
// 'username-taken', 'invalid-password', 'invalid-role', 'own-account' (your own role,
// password reset or delete), 'last-admin'.

// GET /api/users/v1 - every user, by username.
export async function listUsers() {
  return (await apiGet('/api/users/v1')).users;
}

export function getUser(id) {
  return apiGet(`/api/users/v1/${id}`);
}

// POST /api/users/v1 - the new user. `allowed`: { canUpload, allLibraries, libraryIds }.
// A library that doesn't exist (removed meanwhile) is a 400 'invalid-library'.
export function addUser(username, password, role, allowed) {
  return apiPost('/api/users/v1', { username, password, role, ...allowed });
}

// PUT /api/users/v1/{id} - renames, sets the role and what they're allowed (as addUser's);
// the saved user.
export function updateUser(id, username, role, allowed) {
  return apiPut(`/api/users/v1/${id}`, { username, role, ...allowed });
}

// PUT /api/users/v1/{id}/password - 204; signs them out everywhere.
export function resetPassword(id, password) {
  return apiPut(`/api/users/v1/${id}/password`, { password });
}

// DELETE /api/users/v1/{id} - 204; their progress, bookmarks, settings and devices go too.
export function deleteUser(id) {
  return apiDelete(`/api/users/v1/${id}`);
}
