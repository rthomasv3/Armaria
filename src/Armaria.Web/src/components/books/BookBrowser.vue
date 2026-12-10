<script setup>
import { computed, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import IconLibrary from '~icons/lucide/library';
import IconSearchX from '~icons/lucide/search-x';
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
import { coverBar } from './reading.js';
import BrowseToolbar from './BrowseToolbar.vue';
import { changeView, groupKeyOf, isFiltered, queryFromView, viewFromQuery } from './browseView.js';

// A page of books: the header (title, #beside right after it, the count on its right, #subtitle under it), the
// toolbar, and the virtual grid, grouped into sections when a grouping is picked. The
// library, author and series pages are this with a different scope. The view lives in
// the URL query.
const downloads = useDownloadsStore();
const props = defineProps({
  title: { type: String, required: true },
  // The API scope: { libraryId } | { authorId } | { seriesId }.
  scope: { type: Object, required: true },
  // What the grid is of (browseView.js makeContext).
  context: { type: Object, required: true },
  // The genres and tags for the filters ({ genres, tags }); null hides those filters.
  facets: { type: Object, default: null },
  toolbar: { type: Boolean, default: true },
  // Within one series: its name, for the #3 badges.
  seriesName: { type: String, default: null },
  // The last group's title when grouped by series ("No series", "Standalone books").
  noSeriesTitle: { type: String, default: 'No series' },
  // Shown when there are no books at all (not when a filter matches none).
  emptyMessage: { type: String, default: null },
});

const route = useRoute();
const router = useRouter();

const view = computed(() => viewFromQuery(route.query, props.context));
const params = computed(() => ({
  ...props.scope,
  q: view.value.q,
  genre: view.value.genre,
  tag: view.value.tag,
  sort: view.value.sort,
  order: view.value.order,
  group: view.value.group === 'none' ? null : view.value.group,
}));
const listingKey = computed(() => JSON.stringify(params.value));
const listing = useBookListing(params);

function change(changes) {
  router.replace({ query: queryFromView(changeView(view.value, changes, props.context), props.context) });
}

function clearFilters() {
  change({ q: null, genre: null, tag: null });
}

// The grouping of the books on screen, which can trail the URL while a new listing loads.
const shownGroup = computed(() => listing.shown.value?.group ?? 'none');

const noGroupTitles = computed(() => ({ series: props.noSeriesTitle, author: 'No author', genre: 'No genre' }));

function groupLink(group) {
  if (group.key === 'none' || group.id === null) {
    return null;
  }
  switch (shownGroup.value) {
    case 'series':
      return `/series/${group.id}`;
    case 'author':
      return `/authors/${group.id}`;
    // Genres have no page: the link narrows this grid to the genre.
    default:
      return { query: queryFromView(changeView(view.value, { genre: group.name, group: 'none' }, props.context), props.context) };
  }
}

const gridGroups = computed(
  () =>
    listing.groups.value?.map((group) => ({
      key: group.key,
      count: group.count,
      title: group.name ?? noGroupTitles.value[shownGroup.value],
      to: groupLink(group),
    })) ?? null,
);

// The #3 badge, only in a series context: grouped by series, or a series' own page.
function seriesNumber(book) {
  let key = null;
  if (props.seriesName) {
    key = groupKeyOf(props.seriesName);
  } else if (shownGroup.value === 'series' && book.groupKey && book.groupKey !== 'none') {
    key = book.groupKey;
  }
  return key === null ? null : (book.series.find((series) => groupKeyOf(series.name) === key)?.position ?? null);
}

function cover(book) {
  return book.coverUrl ? { src: book.coverUrl, width: book.coverWidth, height: book.coverHeight } : null;
}

const countText = computed(() => {
  const n = listing.total.value;
  const books = `${n.toLocaleString()} ${n === 1 ? 'book' : 'books'}`;
  return isFiltered(view.value) ? `${books} match` : books;
});

const empty = computed(() => !listing.loading.value && !listing.error.value && listing.total.value === 0);

// Nothing to wait for: let Back restore its scroll position now.
watch(
  () => !listing.loading.value && (listing.total.value === 0 || listing.error.value),
  (settled) => settled && contentReady(),
  { immediate: true },
);
</script>

<template>
  <!-- Header, toolbar and books are the Page's own blocks, so the gaps between them
       are the same. The count stays while loading, so nothing below it jumps. -->
  <PageHeader :title="title">
    <template v-if="$slots.beside" #beside><slot name="beside" /></template>
    <template #meta>{{ listing.loading.value || listing.error.value ? ' ' : countText }}</template>
    <template v-if="$slots.subtitle" #subtitle><slot name="subtitle" /></template>
  </PageHeader>

  <!-- A page's own buttons under the header (a series' Download unread). -->
  <div v-if="$slots.actions" class="flex flex-wrap items-center gap-2"><slot name="actions" /></div>

  <BrowseToolbar v-if="toolbar" :view="view" :context="context" :facets="facets" @change="change" />

  <LoadingState v-if="listing.loading.value" kind="grid" :count="18" />
  <ErrorState
    v-else-if="listing.error.value"
    title="Couldn’t load the books"
    :error="listing.error.value"
    :message="listing.error.value.message"
    @retry="listing.retry"
  />
  <EmptyState v-else-if="empty && isFiltered(view)" :icon="IconSearchX" title="No books match" message="Try another filter, or clear them.">
    <template #action>
      <Button @click="clearFilters">Clear filters</Button>
    </template>
  </EmptyState>
  <EmptyState v-else-if="empty" :icon="IconLibrary" title="No books yet" :message="emptyMessage" />
  <VirtualBookGrid
    v-else
    :key="listingKey"
    :total="listing.total.value"
    :groups="gridGroups"
    :books="listing.books.value"
    @need="listing.need"
    @ready="contentReady"
  >
    <template #card="{ book }">
      <BookCard
        :to="`/books/${book.id}`"
        :downloaded="downloads.downloadedBooks.has(book.id)"
        :title="book.title"
        :author="book.authors.join(', ') || null"
        :cover="cover(book)"
        :series-number="seriesNumber(book)"
        v-bind="coverBar(book)"
      >
        <template #menu><BookMenuItems :book-id="book.id" :status="book.status" /></template>
      </BookCard>
    </template>
  </VirtualBookGrid>
</template>
