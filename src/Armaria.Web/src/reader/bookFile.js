// The one way the reader gets a book's bytes: the whole file, as a File for the engine.
// A downloaded book (stores/downloads.js)
// comes from the device, online too; otherwise it's the server's download (revalidated by
// its ETag, so a book opened before comes from the browser's cache). PDFs are the
// exception online: pdf.js reads them by range (pdfFile), so page 1 draws before a big scan
// has arrived. Comics (isComicFile: a CBZ, or an EPUB in a Comics library) come a page at a
// time (comicFile, comicPage), never as the whole file; a downloaded one is read page by
// page from the zip on the device (an EPUB is a zip too).
import { fileDownloadUrl } from '@/api/books.js';
import { apiGet, apiGetFile, apiGetRange } from '@/api/client.js';
import { useDownloadsStore } from '@/stores/downloads.js';

const types = { epub: 'application/epub+zip', azw3: 'application/vnd.amazon.ebook', mobi: 'application/x-mobipocket-ebook', pdf: 'application/pdf', cbz: 'application/vnd.comicbook+zip' };

// The downloaded copy, or null.
async function downloaded(fileId) {
  try {
    return await useDownloadsStore().localFile(fileId);
  } catch {
    return null;
  }
}

// file: { id, format } from the book's edition. onProgress(fraction) while it arrives.
export async function bookFile(bookId, file, onProgress) {
  const local = await downloaded(file.id);
  const blob = local ?? (await apiGetFile(fileDownloadUrl(bookId, file.id), onProgress));
  return new File([blob], `book.${file.format}`, { type: blob.type || types[file.format] || '' });
}

// A PDF, read by range: { length, initialData, readRange(begin, end) -> Uint8Array } for
// pdf.js (end exclusive, as it asks), or { data } when the server sent the whole file.
const firstChunk = 256 * 1024;
export async function pdfFile(bookId, file) {
  const local = await downloaded(file.id);
  if (local) {
    return { data: new Uint8Array(await local.arrayBuffer()) };
  }
  const path = fileDownloadUrl(bookId, file.id);
  const first = await apiGetRange(path, 0, firstChunk - 1);
  if (first.whole || first.bytes.length >= first.total) {
    return { data: first.bytes };
  }
  return {
    length: first.total,
    initialData: first.bytes,
    readRange: async (begin, end) => (await apiGetRange(path, begin, end - 1)).bytes,
  };
}

// Whether a file ({ format, comicPages } from the book's edition) is read a page at a time
// by the comic reader. The server says so (comicPages: any CBZ, and an EPUB in a Comics
// library); a book downloaded before it did has no flag, and then only a CBZ is.
export function isComicFile(file) {
  return file.comicPages ?? file.format === 'cbz';
}

// A comic: { bookId, fileId, dir, pages } for the comic
// reader, `pages` each { width, height, doublePage } in reading order, `dir` the book's or
// its series edition's reading direction ('ltr' | 'rtl' | 'vertical'), null when neither says.
export async function comicFile(bookId, file) {
  const downloads = useDownloadsStore();
  await downloads.whenReady();
  const record = downloads.forFile(file.id);
  const { readingDirection, pages } =
    record?.state === 'done' && record.comic ? record.comic : await apiGet(`/api/books/v1/${bookId}/files/${file.id}/pages`);
  return { bookId, fileId: file.id, dir: readingDirection ?? null, pages };
}

// The one way the comic reader gets a page (index from 0): a Blob, the original, or with a
// width shrunk on the server to that width's step (WebP). Revalidated by its ETag, so a page
// seen before comes from the browser's cache. A downloaded comic's pages come from its zip
// (the originals, whatever the width), by the entry names its page list carries.
export async function comicPage(bookId, fileId, index, width) {
  const zip = await downloadedZip(fileId);
  if (zip) {
    const entry = zip.entries.get(zip.pages[index]?.entry);
    if (!entry) {
      throw new Error(`No page ${index} in the downloaded comic.`);
    }
    return entry.getData(new zip.BlobWriter(imageType(entry.filename)));
  }
  const query = width ? `?width=${width}` : '';
  return apiGetFile(`/api/books/v1/${bookId}/files/${fileId}/pages/${index}${query}`);
}

// A downloaded comic's zip, opened once and kept for the comic in use (the last two).
const zips = new Map();
async function downloadedZip(fileId) {
  const record = useDownloadsStore().forFile(fileId);
  if (record?.state !== 'done' || !record.comic) {
    return null;
  }
  const key = `${fileId}:${record.name}`;
  if (!zips.has(key)) {
    zips.set(
      key,
      (async () => {
        const file = await downloaded(fileId);
        if (!file) {
          return null;
        }
        // foliate-js's own copy of zip.js (vendor/foliate-js/vendor), without web workers as
        // foliate uses it.
        const { configure, ZipReader, BlobReader, BlobWriter } = await import('@/vendor/foliate-js/vendor/zip.js');
        configure({ useWebWorkers: false });
        const entries = await new ZipReader(new BlobReader(file)).getEntries();
        return { entries: new Map(entries.map((e) => [e.filename, e])), pages: record.comic.pages, BlobWriter };
      })().catch((e) => {
        zips.delete(key);
        throw e;
      }),
    );
    while (zips.size > 2) {
      zips.delete(zips.keys().next().value);
    }
  }
  return zips.get(key);
}

function imageType(name) {
  const ext = name.slice(name.lastIndexOf('.') + 1).toLowerCase();
  return { jpg: 'image/jpeg', jpeg: 'image/jpeg', png: 'image/png', webp: 'image/webp', gif: 'image/gif' }[ext] ?? 'application/octet-stream';
}

// What the reader opens, best first (EPUB > AZW3 > MOBI > CBZ > PDF: a comic with both reads
// better as its pages). In a Comics library an EPUB is a comic too and comes after the CBZ.
export const readableFormats = ['epub', 'azw3', 'mobi', 'cbz', 'pdf'];

function formatRank(file) {
  return file.format === 'epub' && isComicFile(file) ? readableFormats.indexOf('cbz') + 0.5 : readableFormats.indexOf(file.format);
}

// What Read opens (and so what Download stores): { edition, file }, or null when there's
// nothing to read. The edition asked for (the book page's switcher), else the one read
// most recently (Continue reading), else the first with a readable file; within it the
// file asked for, else the one last read there, else the best format (pickFile).
// book: the book's details; progress: its progress (positions newest first).
export function readChoice(book, progress, { editionId = null, fileId = null } = {}) {
  if (!book || !progress) {
    return null;
  }
  const editions = book.editions;
  const newest = progress.positions[0];
  const edition =
    editions.find((e) => String(e.id) === String(editionId)) ??
    editions.find((e) => e.id === newest?.editionId) ??
    editions.find((e) => pickFile(e)) ??
    null;
  const saved = progress.positions.find((p) => p.editionId === edition?.id);
  const file = pickFile(edition, fileId ?? saved?.fileId);
  return file ? { edition, file } : null;
}

// The edition's file to open: the one asked for, else the best format there is.
export function pickFile(edition, fileId) {
  const present = (edition?.files ?? []).filter((f) => !f.missing && readableFormats.includes(f.format));
  const asked = present.find((f) => String(f.id) === String(fileId));
  return asked ?? present.sort((a, b) => formatRank(a) - formatRank(b))[0] ?? null;
}
