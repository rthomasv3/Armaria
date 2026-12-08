import { apiGet, apiPut } from './client.js';

// Comics browsing.

// GET /api/libraries/v1/{libraryId}/series?q&genre&tag&sort (name | added | read)&order&offset&limit
// -> { total, series: [{ id, name, bookCount, unit (volume | issue | chapter | book),
// finishedCount, started, allBooks, book }] }: a Comics library's series tiles, `book` the
// first in reading order (listBooks' shape). Returned as { total, books } so a book listing
// can hold it.
export async function listComicSeries(params, offset, limit) {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries({ ...params, libraryId: undefined, group: undefined, offset, limit })) {
    if (value !== null && value !== undefined && value !== '') {
      search.set(key, String(value));
    }
  }
  const body = await apiGet(`/api/libraries/v1/${params.libraryId}/series?${search}`);
  return { total: body.total, books: body.series };
}

// The tiles in a book listing (useBookListing): live hints name books, not series, so any
// hint reloads.
export const comicSeriesSource = { list: listComicSeries, groups: null, byBookId: false };

// PUT /api/series/v1/{id}/editions/{seriesEditionId} -> the series (getSeries' shape):
// direction 'ltr' | 'rtl' | 'vertical', or null to clear it.
export function setReadingDirection(seriesId, seriesEditionId, direction) {
  return apiPut(`/api/series/v1/${seriesId}/editions/${seriesEditionId}`, { readingDirection: direction });
}

// "Vol. 3", "#12", "Ch. 40.5", "Vol. 3, Ch. 22"; null for a Special.
export function numberLabel(item) {
  const parts = [];
  if (item.volumeNumber !== null && item.volumeNumber !== undefined) {
    parts.push(item.volumeKind === 'issue' ? `#${item.volumeNumber}` : `Vol. ${item.volumeNumber}`);
  }
  if (item.chapterNumber !== null && item.chapterNumber !== undefined) {
    parts.push(`Ch. ${item.chapterNumber}`);
  }
  return parts.length ? parts.join(', ') : null;
}

export const directionNames = { ltr: 'Left to right', rtl: 'Right to left', vertical: 'Vertical scroll' };
