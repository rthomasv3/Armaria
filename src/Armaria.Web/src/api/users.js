import { apiDelete, apiGet, apiPost, apiPut } from './client.js';

// User: { id, username, role: 'admin' | 'user', createdAt, lastActiveAt (null: never signed in) }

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

// POST /api/users/v1 - the new user.
export function addUser(username, password, role) {
  return apiPost('/api/users/v1', { username, password, role });
}

// PUT /api/users/v1/{id} - renames and sets the role; the saved user.
export function updateUser(id, username, role) {
  return apiPut(`/api/users/v1/${id}`, { username, role });
}

// PUT /api/users/v1/{id}/password - 204; signs them out everywhere.
export function resetPassword(id, password) {
  return apiPut(`/api/users/v1/${id}/password`, { password });
}

// DELETE /api/users/v1/{id} - 204; their progress, bookmarks, settings and devices go too.
export function deleteUser(id) {
  return apiDelete(`/api/users/v1/${id}`);
}
