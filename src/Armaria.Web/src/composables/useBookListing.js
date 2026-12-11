import { ref, shallowReactive, shallowRef, watch } from 'vue';
import { listBookGroups, listBooks, listBooksByIds } from '@/api/books.js';
import { groupKeyOf } from '@/components/books/browseView.js';
import { keeps } from './kept.js';
import { useLiveHints } from './useLiveHints.js';

// One book listing (a library's grid, later an author's or series'), fetched a slice at
// a time as the virtual grid asks for them. `params` is a ref or computed of the API
// parameters (scope, filters, sort, group); a change starts a new listing.
//   total, groups   known after the first response (VirtualBookGrid's height)
//   books           sparse, by index; filled as slices arrive
//   shown           the params of the listing on screen (the old one until a new one arrives)
//   need(range)     the grid's `need` event: fetches the slices that cover it
// The last few listings are kept, so coming back from a book page draws the grid at once
// and the scroll position can be restored.
// Live updates refresh it in place,
// with the books on screen kept until the new ones arrive and the scroll position left
// alone: books added or removed (or a library change, or a reconnect) fetch the listing
// again; books updated refetch the slices holding them, and the listing when a slice no
// longer holds the same books (a book moved in the sort, or left the filter); in a grouped
// listing the edited cards change where they are and the groups wait for the next visit,
// which fetches it again. Any books hint makes the other kept listings stale, so they're
// dropped. A progress hint (this user read, finished or cleared a book) refetches the
// slices holding those books.

const pageSize = 100;
const kept = 4;
const cache = new Map();

// Forgotten when what the user can see may have changed while no listing was on screen to
// hear of it (kept.js). A listing on screen reloads itself (below).
keeps(() => cache.clear());

// The books API, or another listing of the same shape (a Comics library's series tiles):
//   list(params, offset, limit) -> { total, books }
//   groups(params)              -> { groups } (only called when params.group is set)
//   byBookId                    items are books, so a books / progress hint refetches just
//                               the slices holding those ids; otherwise any hint reloads
export const bookSource = { list: listBooks, groups: listBookGroups, byBookId: true };

// An edited book's row keeps its group's key, so its #3 badge goes with the header it's
// under; a standalone book just put in a series shows its new number there.
function keptGroupKey(row, book, group) {
  if (group === 'series' && row.groupKey === 'none' && book.series.length) {
    return groupKeyOf(book.series[0].name);
  }
  return row.groupKey;
}

export function useBookListing(params, source = bookSource) {
  const total = ref(0);
  const groups = shallowRef(null);
  const books = shallowRef([]);
  const shown = shallowRef(null);
  const loading = ref(true);
  const error = ref(null);

  let current = null;
  let wanted = null;

  function show(listing) {
    current = listing;
    total.value = listing.total;
    groups.value = listing.groups;
    books.value = listing.books;
    shown.value = listing.params;
  }

  function fill(listing, offset, items) {
    items.forEach((book, i) => {
      listing.books[offset + i] = book;
    });
  }

  async function open(value) {
    const key = JSON.stringify(value);
    error.value = null;
    const cached = cache.get(key);
    if (cached) {
      cache.delete(key);
      cache.set(key, cached);
      show(cached);
      loading.value = false;
      return;
    }

    // A new filter or sort keeps the old books up until the new ones arrive (no flash of
    // skeletons while typing); only a first load shows the loading state.
    loading.value = current === null;
    try {
      const [grouped, first] = await Promise.all([
        value.group ? source.groups(value) : Promise.resolve(null),
        source.list(value, 0, pageSize),
      ]);
      if (JSON.stringify(params.value) !== key) {
        return;
      }
      // A first response always has its total; none would break the grid, so it's taken as 0.
      const count = first.total ?? 0;
      const listing = {
        params: value,
        total: count,
        groups: grouped ? grouped.groups : null,
        // Shallow: each slot is watched (a book arriving redraws its card), not each book.
        books: shallowReactive(new Array(count)),
        loaded: new Set([0]),
        pending: new Set(),
      };
      fill(listing, 0, first.books);
      cache.set(key, listing);
      if (cache.size > kept) {
        cache.delete(cache.keys().next().value);
      }
      show(listing);
      if (wanted) {
        need(wanted);
      }
    } catch (e) {
      if (JSON.stringify(params.value) === key) {
        current = null;
        error.value = e;
      }
    } finally {
      if (JSON.stringify(params.value) === key) {
        loading.value = false;
      }
    }
  }

  function need(range) {
    wanted = range;
    const listing = current;
    if (!listing || error.value) {
      return;
    }
    const firstPage = Math.floor(range.start / pageSize);
    const lastPage = Math.floor((range.end - 1) / pageSize);
    for (let page = firstPage; page <= lastPage; page++) {
      if (!listing.loaded.has(page) && !listing.pending.has(page)) {
        fetchPage(listing, page);
      }
    }
  }

  async function fetchPage(listing, page) {
    listing.pending.add(page);
    try {
      const body = await source.list(listing.params, page * pageSize, pageSize);
      listing.loaded.add(page);
      fill(listing, page * pageSize, body.books);
    } catch (e) {
      if (listing === current) {
        error.value = e;
      }
    } finally {
      listing.pending.delete(page);
    }
  }

  // After an error: the first response again, or the slices that failed.
  function retry() {
    error.value = null;
    if (current) {
      if (wanted) {
        need(wanted);
      }
    } else {
      open(params.value);
    }
  }

  // The listing again, with the slices on screen fetched before it's shown, so nothing
  // flashes. A failure keeps what's shown; the next hint or visit catches up.
  let reloads = 0;
  async function reload() {
    if (!current) {
      return;
    }
    const request = ++reloads;
    const value = params.value;
    const key = JSON.stringify(value);
    const pages = new Set([0]);
    if (wanted && wanted.end > wanted.start) {
      for (let page = Math.floor(wanted.start / pageSize); page <= Math.floor((wanted.end - 1) / pageSize); page++) {
        pages.add(page);
      }
    }
    try {
      const order = [...pages];
      const [grouped, ...bodies] = await Promise.all([
        value.group ? source.groups(value) : Promise.resolve(null),
        ...order.map((page) => source.list(value, page * pageSize, pageSize)),
      ]);
      if (request !== reloads || JSON.stringify(params.value) !== key) {
        return;
      }
      const total = bodies[0].total ?? 0;
      const listing = {
        params: value,
        total,
        groups: grouped ? grouped.groups : null,
        books: shallowReactive(new Array(total)),
        loaded: new Set(),
        pending: new Set(),
      };
      order.forEach((page, i) => {
        if (page * pageSize < total) {
          listing.loaded.add(page);
          fill(listing, page * pageSize, bodies[i].books);
        }
      });
      cache.set(key, listing);
      error.value = null;
      show(listing);
      if (wanted) {
        need(wanted);
      }
    } catch {
      // See above.
    }
  }

  // Books edited in a grouped listing: an edit can move a book to another group (a series
  // added), and with it every book in between. So nothing moves while the page is open:
  // the edited cards are fetched by id and change where they are, under the headers they're
  // under, and the listing is no longer kept, so the next visit fetches it with the new
  // groups.
  async function refreshEdited(listing, ids) {
    const asked = new Set(ids.map(String));
    const shownIds = [...new Set(listing.books.filter((book) => book && asked.has(String(book.id))).map((book) => book.id))];
    try {
      const fresh = [];
      for (let i = 0; i < shownIds.length; i += 500) {
        fresh.push(...(await listBooksByIds(shownIds.slice(i, i + 500))).books);
      }
      if (listing !== current) {
        return;
      }
      cache.delete(JSON.stringify(listing.params));
      const byId = new Map(fresh.map((book) => [String(book.id), book]));
      listing.books.forEach((row, index) => {
        const book = byId.get(String(row.id));
        if (book) {
          listing.books[index] = { ...book, groupKey: keptGroupKey(row, book, listing.params.group) };
        }
      });
    } catch {
      // The next hint or visit catches up.
    }
  }

  // The loaded slices holding these books, fetched again in place; if one comes back with
  // other books in it, the listing is reloaded instead.
  async function refreshBooks(ids, { edited = false } = {}) {
    const listing = current;
    if (!listing) {
      return;
    }
    if (edited && listing.groups) {
      refreshEdited(listing, ids);
      return;
    }
    const wantedIds = new Set(ids.map(String));
    const pages = [...listing.loaded].filter((page) =>
      listing.books.slice(page * pageSize, (page + 1) * pageSize).some((book) => book && wantedIds.has(String(book.id))),
    );
    try {
      const bodies = await Promise.all(pages.map((page) => source.list(listing.params, page * pageSize, pageSize)));
      if (listing !== current) {
        return;
      }
      const same = pages.every((page, i) => {
        const before = listing.books.slice(page * pageSize, (page + 1) * pageSize).map((book) => book?.id);
        const after = bodies[i].books.map((book) => book.id);
        return before.length === after.length && new Set([...before, ...after]).size === before.length;
      });
      if (same) {
        pages.forEach((page, i) => fill(listing, page * pageSize, bodies[i].books));
      } else {
        reload();
      }
    } catch {
      // The next hint or visit catches up.
    }
  }

  function dropOthers() {
    for (const [key, listing] of cache) {
      if (listing !== current) {
        cache.delete(key);
      }
    }
  }

  useLiveHints((hint) => {
    if (hint.type === 'books') {
      dropOthers();
      if (hint.added.length || hint.removed.length || !source.byBookId) {
        reload();
      } else {
        refreshBooks(hint.updated, { edited: true });
      }
    } else if (hint.type === 'progress') {
      // A bar, a status or (sorted by last read) an order changed: the slices holding
      // those books. Other kept listings may be stale too.
      dropOthers();
      if (source.byBookId) {
        refreshBooks(hint.bookIds);
      } else {
        reload();
      }
    } else if (hint.type === 'libraries' || hint.type === 'reconnected') {
      dropOthers();
      reload();
    }
  });

  // By value: a new params object with the same values isn't a new listing.
  watch(
    () => JSON.stringify(params.value),
    () => {
      wanted = null;
      open(params.value);
    },
    { immediate: true },
  );

  return { total, groups, books, shown, loading, error, need, retry };
}
