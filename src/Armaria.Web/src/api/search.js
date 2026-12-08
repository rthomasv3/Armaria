import { apiGet } from './client.js';

// GET /api/search/v1?q=&kinds=&offset=&limit= -> { total, results: [{ kind ("book" | "author"
// | "series"), id, name, matchField ("name" | "subtitle" | "sortName"), matchStart,
// matchLength, subtitle, coverUrl, coverWidth, coverHeight, sortName, bookCount, authors }] }:
// titles and names containing q as a phrase, best first, across every library the user can
// see. kinds: any of books, authors, series. q is at most 200 characters; limit at most 100.
export function search(q, kinds, offset, limit) {
  const params = new URLSearchParams({ q, kinds: kinds.join(','), offset: String(offset), limit: String(limit) });
  return apiGet(`/api/search/v1?${params}`);
}
