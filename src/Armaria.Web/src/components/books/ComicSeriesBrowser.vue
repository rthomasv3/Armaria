<script setup>
import { computed, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import IconLibrary from '~icons/lucide/library';
import IconSearchX from '~icons/lucide/search-x';
import { comicSeriesSource } from '@/api/comics.js';
import { useBookListing } from '@/composables/useBookListing.js';
import { contentReady } from '@/scroll.js';
import { useDownloadsStore } from '@/stores/downloads.js';
import BookCard from '@/ui/BookCard.vue';
import Button from '@/ui/Button.vue';
import EmptyState from '@/ui/EmptyState.vue';
import ErrorState from '@/ui/ErrorState.vue';
import LoadingState from '@/ui/LoadingState.vue';
import PageHeader from '@/ui/PageHeader.vue';
import VirtualBookGrid from '@/ui/VirtualBookGrid.vue';
import BookMenuItems from './BookMenuItems.vue';
import BrowseToolbar from './BrowseToolbar.vue';
import { changeView, comicsContext, isFiltered, queryFromView, viewFromQuery } from './browseView.js';
import { coverBar } from './reading.js';

// A Comics library's grid: one tile per series, its first
// book's cover, the series name and a count in its unit, finished-of-all as the bar
// (hidden until one is started). A series of one is its book's card. Filter, genre, tag
// and sort (Series name, Date added, Last read) live in the URL query, as for books.
const downloads = useDownloadsStore();
const props = defineProps({
  library: { type: Object, required: true },
  facets: { type: Object, default: null },
});

const route = useRoute();
const router = useRouter();

const view = computed(() => viewFromQuery(route.query, comicsContext));
const params = computed(() => ({
  libraryId: props.library.id,
  q: view.value.q,
  genre: view.value.genre,
  tag: view.value.tag,
  sort: view.value.sort,
  order: view.value.order,
}));
const listingKey = computed(() => JSON.stringify(params.value));
const listing = useBookListing(params, comicSeriesSource);

function change(changes) {
  router.replace({ query: queryFromView(changeView(view.value, changes, comicsContext), comicsContext) });
}

function clearFilters() {
  change({ q: null, genre: null, tag: null });
}

const units = { volume: ['volume', 'volumes'], issue: ['issue', 'issues'], chapter: ['chapter', 'chapters'], book: ['book', 'books'] };

function countText(n, unit) {
  return `${n.toLocaleString()} ${units[unit][n === 1 ? 0 : 1]}`;
}

function cover(book) {
  return book.coverUrl ? { src: book.coverUrl, width: book.coverWidth, height: book.coverHeight } : null;
}

// Finished books out of all; hidden until one is started.
function seriesBar(tile) {
  return {
    finished: tile.bookCount > 0 && tile.finishedCount === tile.bookCount,
    progress: tile.started && tile.finishedCount < tile.bookCount ? tile.finishedCount / tile.bookCount : null,
  };
}

const headerCount = computed(() => {
  const n = listing.total.value;
  const series = `${n.toLocaleString()} series`;
  return isFiltered(view.value) ? `${series} match` : series;
});

const empty = computed(() => !listing.loading.value && !listing.error.value && listing.total.value === 0);

watch(
  () => !listing.loading.value && (listing.total.value === 0 || listing.error.value),
  (settled) => settled && contentReady(),
  { immediate: true },
);
</script>

<template>
  <PageHeader :title="library.name">
    <template v-if="$slots.beside" #beside><slot name="beside" /></template>
    <template #meta>{{ listing.loading.value || listing.error.value ? ' ' : headerCount }}</template>
  </PageHeader>

  <BrowseToolbar :view="view" :context="comicsContext" :facets="facets" @change="change" />

  <LoadingState v-if="listing.loading.value" kind="grid" :count="18" />
  <ErrorState v-else-if="listing.error.value" title="Couldn’t load the series" :error="listing.error.value" :message="listing.error.value.message" @retry="listing.retry" />
  <EmptyState v-else-if="empty && isFiltered(view)" :icon="IconSearchX" title="No series match" message="Try another filter, or clear them.">
    <template #action>
      <Button @click="clearFilters">Clear filters</Button>
    </template>
  </EmptyState>
  <EmptyState v-else-if="empty" :icon="IconLibrary" title="No comics yet" message="Comics in this library’s folder show up here once they’re found." />
  <VirtualBookGrid
    v-else
    :key="listingKey"
    :total="listing.total.value"
    :books="listing.books.value"
    @need="listing.need"
    @ready="contentReady"
  >
    <template #card="{ book: tile }">
      <BookCard
        v-if="tile.allBooks === 1"
        :to="`/books/${tile.book.id}`"
        :downloaded="downloads.downloadedBooks.has(tile.book.id)"
        :title="tile.book.title"
        :author="tile.book.authors.join(', ') || null"
        :cover="cover(tile.book)"
        v-bind="coverBar(tile.book)"
      >
        <template #menu><BookMenuItems :book-id="tile.book.id" :status="tile.book.status" /></template>
      </BookCard>
      <BookCard
        v-else
        :to="`/series/${tile.id}`"
        :title="tile.name"
        :author="countText(tile.bookCount, tile.unit)"
        :cover="cover(tile.book)"
        v-bind="seriesBar(tile)"
      />
    </template>
  </VirtualBookGrid>
</template>
