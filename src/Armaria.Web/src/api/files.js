import { apiGet } from './client.js';

// GET /api/files/v1?ids= - where downloaded files stand now: [{ id, bookId, editionId,
// sha256, missing }] for the ones this user can still see (a file left out is gone).
// Up to 500 ids a request.
export async function listFileStates(ids) {
  return (await apiGet(`/api/files/v1?ids=${ids.join(',')}`)).files;
}
