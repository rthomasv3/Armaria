<script setup>
import { ref, watch } from 'vue';
import { useRoute } from 'vue-router';
import IconDownload from '~icons/lucide/download';
import { getSeries, listBooks } from '@/api/books.js';
import BookBrowser from '@/components/books/BookBrowser.vue';
import ComicSeries from '@/components/books/ComicSeries.vue';
import Byline from '@/components/books/Byline.vue';
import DownloadUnreadDialog from '@/components/downloads/DownloadUnreadDialog.vue';
import { makeContext } from '@/components/books/browseView.js';
import { usePageTitle } from '@/composables/usePageTitle.js';
import { names, useLiveHints } from '@/composables/useLiveHints.js';
import { useResource } from '@/composables/useResource.js';
import { contentReady } from '@/scroll.js';
import { useDownloadsStore } from '@/stores/downloads.js';
import ActionBar from '@/ui/ActionBar.vue';
import Button from '@/ui/Button.vue';
import EmptyState from '@/ui/EmptyState.vue';
import ErrorState from '@/ui/ErrorState.vue';
import LoadingState from '@/ui/LoadingState.vue';
import Page from '@/ui/Page.vue';

// A series' books in series order with their #numbers, from every library the user can
// see (same-named series in different libraries are one series). A series in a Comics
// library is its own page (ComicSeries): series editions, volumes, chapters, Specials.
const route = useRoute();
const series = useResource(() => route.params.seriesId, getSeries);
usePageTitle(() => series.data.value?.name);

// Let Back restore the scroll position once the page is drawn. A comic series is drawn
// from the series itself; a book series' grid (BookBrowser) says so on its own.
watch(
  () => !series.loading.value && !(series.data.value && !series.data.value.comic),
  (settled) => settled && contentReady(),
  { immediate: true, flush: 'post' },
);

// The name and count can change with any book. A book series' grid refreshes its own
// cards; a comic series is drawn from the series itself, reading state included (the
// bars, "Up next", the reading button), so it's fetched again when one of its books is
// read or marked.
const comicBookIds = () => series.data.value?.comic?.seriesEditions.flatMap((edition) => edition.books.map((item) => item.book.id)) ?? [];
useLiveHints((hint) => {
  if (['books', 'libraries', 'reconnected'].includes(hint.type) || (hint.type === 'progress' && names(hint.bookIds, comicBookIds()))) {
    series.refresh();
  }
});

const context = makeContext({ seriesScope: true, groups: ['none'] });

// Download unread: the series' books that aren't finished, in series order (one listing).
const downloads = useDownloadsStore();
const downloadingUnread = ref(false);
async function unreadIds() {
  const { books } = await listBooks({ seriesId: series.data.value.id, sort: 'series' }, 0, 500);
  return books.filter((book) => book.status !== 'finished').map((book) => book.id);
}
const seriesActions = [{ key: 'download', label: 'Download unread', icon: IconDownload, select: () => (downloadingUnread.value = true) }];
const bookCount = (n) => `${n.toLocaleString()} ${n === 1 ? 'book' : 'books'}`;
</script>

<template>
  <Page>
    <LoadingState v-if="series.loading.value" kind="browser" subtitle :actions="downloads.supported" :count="18" />
    <EmptyState v-else-if="series.notFound.value" title="This series isn’t here" message="It may have been removed, or its books are in a library you can’t see.">
      <template #action>
        <Button to="/libraries">See all libraries</Button>
      </template>
    </EmptyState>
    <ErrorState v-else-if="series.error.value" title="Couldn’t load this series" :error="series.error.value" :message="series.error.value.message" @retry="series.reload" />
    <ComicSeries v-else-if="series.data.value.comic" :series="series.data.value" @changed="series.data.value = $event" />
    <BookBrowser
      v-else
      :title="series.data.value.name"
      :scope="{ seriesId: series.data.value.id }"
      :context="context"
      :toolbar="false"
      :series-name="series.data.value.name"
    >
      <template v-if="series.data.value.authors.length" #subtitle>
        <Byline :people="series.data.value.authors" :limit="3" />
      </template>
      <template v-if="downloads.supported" #actions>
        <ActionBar class="w-full" :actions="seriesActions" />
      </template>
    </BookBrowser>
    <DownloadUnreadDialog v-if="series.data.value && !series.data.value.comic" v-model:open="downloadingUnread" :book-ids="unreadIds" :count="bookCount" />
  </Page>
</template>
