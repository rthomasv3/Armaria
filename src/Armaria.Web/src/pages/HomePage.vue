<script>
import { keeps } from '@/composables/kept.js';

// Rows already fetched, so Back to Home draws at once. Every row but Discover is fetched
// again behind the one on screen; Discover keeps its picks for the visit they were shown in
// (history entry), so Back from a book finds the same books, and a new visit reshuffles.
// Live updates: a row is fetched again when books are added or removed or one of its own
// changes, and the reading rows on any progress hint (a book can join or leave them);
// Discover keeps its picks, fetching just the ones a hint names by id (dropping gone
// ones), so it never reshuffles. An empty Discover picks once books arrive.
const cache = { reading: null, next: null, again: null, recent: null, discover: new Map() };

// Forgotten when the signed-in user changes or what they can see may have changed while
// Home wasn't on screen (kept.js); on screen, it follows the hints itself.
keeps(() => {
  cache.reading = null;
  cache.next = null;
  cache.again = null;
  cache.recent = null;
  cache.discover.clear();
});

// What Home drew last on this device (the opening block, which rows), so its skeleton has
// the same shape and nothing moves when the rows arrive: the block, and as many rows.
// Which rows they'll be this time isn't known, so the skeleton's rows have no headings in
// words. A first visit guesses a new reader's Home: two rows (Recently added, Discover).
const layoutKey = 'armaria.homeLayout';
function savedLayout() {
  try {
    const saved = JSON.parse(localStorage.getItem(layoutKey));
    if (saved && typeof saved.now === 'boolean' && Array.isArray(saved.rows)) {
      return saved;
    }
  } catch {
    // Storage blocked or unreadable: the guess below.
  }
  return { now: false, rows: ['recent', 'discover'] };
}
const discoverVisits = 20;
</script>

<script setup>
import { computed, ref, shallowRef, watch } from 'vue';
import IconLibrary from '~icons/lucide/library';
import IconPlus from '~icons/lucide/plus';
import { continueReading, discoverBooks, listBooks, listBooksByIds, nextInSeries, readAgain } from '@/api/books.js';
import { getProgress } from '@/api/progress.js';
import BookMenuItems from '@/components/books/BookMenuItems.vue';
import NowReading from '@/components/books/NowReading.vue';
import { coverBar } from '@/components/books/reading.js';
import LibraryDialog from '@/components/settings/LibraryDialog.vue';
import { names, useLiveHints } from '@/composables/useLiveHints.js';
import { contentReady } from '@/scroll.js';
import { useDownloadsStore } from '@/stores/downloads.js';
import { useLibrariesStore } from '@/stores/libraries.js';
import { useSessionStore } from '@/stores/session.js';
import BookCard from '@/ui/BookCard.vue';
import BookCardSkeleton from '@/ui/BookCardSkeleton.vue';
import BookRow from '@/ui/BookRow.vue';
import Button from '@/ui/Button.vue';
import EmptyState from '@/ui/EmptyState.vue';
import ErrorState from '@/ui/ErrorState.vue';
import LoadingState from '@/ui/LoadingState.vue';
import Page from '@/ui/Page.vue';

// Home: one page across every library the user can see. It opens with the book read most
// recently (NowReading), then a row per kind of book: Continue reading (the rest of the
// books in progress), Next in series, Recently added, Discover, Read again. A row with
// nothing in it is hidden. Until there's a library, it says what to do.
const downloads = useDownloadsStore();
const libraries = useLibrariesStore();
const session = useSessionStore();
// Admins add the first library from the empty state.
const adding = ref(false);

// The libraries list (the app shell loads it) didn't arrive: Home has nothing to wait for.
const retryingLibraries = ref(false);
async function retryLibraries() {
  retryingLibraries.value = true;
  try {
    await libraries.load();
  } catch {
    // Still failing; the error stays.
  } finally {
    retryingLibraries.value = false;
  }
}

const rowLength = 24;
const visit = history.state?.position ?? null;

// One row's books: null until they arrive (or while failed with nothing to show).
function useRow(load, cached, keep) {
  const books = shallowRef(cached);
  const failed = shallowRef(null);
  async function fetch() {
    failed.value = null;
    try {
      const result = (await load()).books;
      books.value = result;
      keep(result);
    } catch (e) {
      if (books.value === null) {
        failed.value = e;
      }
    }
  }
  function set(list) {
    books.value = list;
    keep(list);
  }
  return { books, failed, fetch, set };
}

// Continue reading's first book opens Home, its place loaded with it (so the block draws
// whole); the row holds the rest.
async function loadReading() {
  const result = await continueReading(rowLength + 1);
  const first = result.books[0];
  const place = first ? ((await getProgress(first.id).catch(() => null))?.positions[0] ?? null) : null;
  return { books: result.books.map((book, i) => (i === 0 ? { ...book, place } : book)) };
}

const reading = useRow(
  loadReading,
  cache.reading,
  (books) => (cache.reading = books),
);
const next = useRow(
  () => nextInSeries(rowLength),
  cache.next,
  (books) => (cache.next = books),
);
const again = useRow(
  () => readAgain(rowLength),
  cache.again,
  (books) => (cache.again = books),
);
const recent = useRow(
  () => listBooks({ sort: 'added', order: 'desc' }, 0, rowLength),
  cache.recent,
  (books) => (cache.recent = books),
);
const discover = useRow(() => discoverBooks(rowLength), cache.discover.get(visit) ?? null, (books) => {
  cache.discover.set(visit, books);
  if (cache.discover.size > discoverVisits) {
    cache.discover.delete(cache.discover.keys().next().value);
  }
});

const nowReading = computed(() => reading.books.value?.[0] ?? null);
const alsoReading = computed(() => (reading.books.value === null ? null : reading.books.value.slice(1)));

const rows = [
  { key: 'reading', title: 'Continue reading', ...reading, books: alsoReading },
  { key: 'next', title: 'Next in series', ...next },
  { key: 'recent', title: 'Recently added', ...recent },
  { key: 'discover', title: 'Discover', ...discover },
  { key: 'again', title: 'Read again', ...again },
];
const readingRows = [reading, next, again];

// Rows are fetched once there's a library to fetch from; Discover only when this visit
// hasn't picked its books yet.
watch(
  () => libraries.loaded && libraries.libraries.length > 0,
  (ready) => {
    if (ready) {
      readingRows.forEach((row) => row.fetch());
      recent.fetch();
      if (discover.books.value === null) {
        discover.fetch();
      }
    }
  },
  { immediate: true },
);

// Discover's picks, with these ids fetched again (gone or hidden ones dropped).
async function refreshPicks(ids) {
  const picks = discover.books.value;
  try {
    const fresh = (await listBooksByIds(ids)).books;
    if (discover.books.value !== picks) {
      return;
    }
    const byId = new Map(fresh.map((book) => [String(book.id), book]));
    const asked = new Set(ids.map(String));
    discover.set(
      picks.flatMap((book) => {
        const id = String(book.id);
        return !asked.has(id) ? [book] : byId.has(id) ? [byId.get(id)] : [];
      }),
    );
  } catch {
    // The next hint or visit catches up.
  }
}

useLiveHints((hint) => {
  if (!libraries.loaded || libraries.libraries.length === 0) {
    // Until there's a library the rows aren't fetched; a new one starts them (above).
    return;
  }
  const picks = discover.books.value;
  const holds = (row, ids) => names(ids, row.books.value?.map((b) => b.id) ?? []);
  if (hint.type === 'progress') {
    readingRows.forEach((row) => row.fetch());
    if (holds(recent, hint.bookIds)) {
      recent.fetch();
    }
    const touched = picks?.map((book) => book.id).filter((id) => names(hint.bookIds, [id])) ?? [];
    if (touched.length) {
      refreshPicks(touched);
    }
  } else if (hint.type === 'books') {
    for (const row of readingRows) {
      if (holds(row, hint.updated) || holds(row, hint.removed)) {
        row.fetch();
      }
    }
    if (hint.added.length || hint.removed.length || holds(recent, hint.updated)) {
      recent.fetch();
    }
    if (picks?.length === 0 && hint.added.length) {
      discover.fetch();
    } else if (picks?.length) {
      const removed = new Set(hint.removed.map(String));
      const kept = picks.filter((book) => !removed.has(String(book.id)));
      if (kept.length !== picks.length) {
        discover.set(kept);
      }
      const touched = kept.map((book) => book.id).filter((id) => names(hint.updated, [id]));
      if (touched.length) {
        refreshPicks(touched);
      }
    }
  } else if (hint.type === 'libraries' || hint.type === 'reconnected') {
    readingRows.forEach((row) => row.fetch());
    recent.fetch();
    if (picks?.length) {
      refreshPicks(picks.map((book) => book.id));
    } else if (picks) {
      discover.fetch();
    }
  }
});

const failedRows = computed(() => rows.filter((row) => row.failed.value));
const settled = computed(() => rows.every((row) => row.books.value !== null || row.failed.value));
const noBooks = computed(() => !nowReading.value && rows.every((row) => row.books.value?.length === 0));

// Drawn once every row has answered (all at once, in its final shape); remembered for the
// next visit's skeleton.
const layout = savedLayout();
const skeletonRows = rows.filter((row) => layout.rows.includes(row.key));
watch(settled, (done) => {
  if (done) {
    const drawn = { now: Boolean(nowReading.value), rows: rows.filter((row) => row.books.value?.length).map((row) => row.key) };
    try {
      localStorage.setItem(layoutKey, JSON.stringify(drawn));
    } catch {
      // Storage blocked: the next visit guesses.
    }
  }
}, { immediate: true });

function retry() {
  failedRows.value.forEach((row) => row.fetch());
}

function cover(book) {
  return book.coverUrl ? { src: book.coverUrl, width: book.coverWidth, height: book.coverHeight } : null;
}

// Let Back restore the scroll position once the rows are drawn.
watch(
  () => (libraries.loaded && libraries.libraries.length === 0) || settled.value,
  (ready) => ready && contentReady(),
  { immediate: true },
);
</script>

<template>
  <Page>
    <ErrorState
      v-if="!libraries.loaded && libraries.error"
      title="Couldn’t load your books"
      :error="libraries.error"
      :message="libraries.error.message"
      :retrying="retryingLibraries"
      @retry="retryLibraries"
    />
    <EmptyState
      v-else-if="libraries.loaded && libraries.libraries.length === 0"
      :icon="IconLibrary"
      :title="session.isAdmin ? 'No libraries yet' : 'No books yet'"
      :message="
        session.isAdmin
          ? 'Add a library, a folder of books on the server, to start browsing.'
          : 'Once an admin gives you access to a library, its books show up here.'
      "
    >
      <template v-if="session.isAdmin" #action>
        <Button variant="primary" :icon="IconPlus" @click="adding = true">Add library</Button>
      </template>
    </EmptyState>
    <EmptyState
      v-else-if="libraries.loaded && noBooks"
      :icon="IconLibrary"
      title="No books yet"
      message="Books show up here as soon as a library scan finds them."
    />

    <!-- One loading state from the start: while the list of libraries is still on its way
         (nothing is known yet), and then while the rows are. -->
    <template v-else-if="!libraries.loaded || !settled">
      <LoadingState v-if="layout.now" kind="now" />
      <!-- The opening block's skeleton says "Loading" to a screen reader; without it, this does. -->
      <span v-else class="sr-only" role="status" aria-live="polite">Loading</span>
      <BookRow v-for="row in skeletonRows" :key="row.key" loading :items="8">
        <BookCardSkeleton v-for="i in 8" :key="i" />
      </BookRow>
    </template>

    <template v-else>
      <NowReading v-if="nowReading" :key="nowReading.id" :book="nowReading" :place="nowReading.place" />
      <template v-for="row in rows" :key="row.key">
        <BookRow v-if="row.books.value?.length" :title="row.title" :items="row.books.value.length">
          <BookCard
            v-for="book in row.books.value"
            :key="book.id"
            :to="`/books/${book.id}`"
            :downloaded="downloads.downloadedBooks.has(book.id)"
            :title="book.title"
            :author="book.authors.join(', ') || null"
            :cover="cover(book)"
            v-bind="coverBar(book)"
          >
            <template #menu><BookMenuItems :book-id="book.id" :status="book.status" /></template>
          </BookCard>
        </BookRow>
      </template>
      <ErrorState
        v-if="failedRows.length"
        :title="failedRows.length === rows.length ? 'Couldn’t load your books' : `Couldn’t load ${failedRows.map((row) => row.title).join(' and ')}`"
        :error="failedRows[0].failed.value"
        :message="failedRows[0].failed.value.message"
        @retry="retry"
      />
    </template>
    <LibraryDialog v-if="session.isAdmin" v-model:open="adding" @saved="libraries.load()" />
  </Page>
</template>
