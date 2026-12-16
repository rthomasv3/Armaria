<script setup>
import { useRoute } from 'vue-router';
import { getAuthor } from '@/api/books.js';
import BookBrowser from '@/components/books/BookBrowser.vue';
import { makeContext } from '@/components/books/browseView.js';
import { usePageTitle } from '@/composables/usePageTitle.js';
import { useLiveHints } from '@/composables/useLiveHints.js';
import { useResource } from '@/composables/useResource.js';
import Button from '@/ui/Button.vue';
import EmptyState from '@/ui/EmptyState.vue';
import ErrorState from '@/ui/ErrorState.vue';
import LoadingState from '@/ui/LoadingState.vue';
import Page from '@/ui/Page.vue';

// An author's books from every library the user can see, grouped by series by default
// (standalone books last), with the library page's controls.
const route = useRoute();
const author = useResource(() => route.params.authorId, getAuthor);
usePageTitle(() => author.data.value?.name);

// The name and count can change with any book (the grid refreshes itself).
useLiveHints((hint) => {
  if (['books', 'libraries', 'reconnected'].includes(hint.type)) {
    author.refresh();
  }
});

const context = makeContext({ defaultGroup: 'series', groups: ['none', 'series', 'genre'] });
</script>

<template>
  <Page>
    <LoadingState v-if="author.loading.value" kind="browser" toolbar :count="18" />
    <EmptyState v-else-if="author.notFound.value" title="This author isn’t here" message="They may have been removed, or their books are in a library you can’t see.">
      <template #action>
        <Button to="/libraries">See all libraries</Button>
      </template>
    </EmptyState>
    <ErrorState v-else-if="author.error.value" title="Couldn’t load this author" :error="author.error.value" :message="author.error.value.message" @retry="author.reload" />
    <BookBrowser
      v-else
      :title="author.data.value.name"
      :scope="{ authorId: author.data.value.id }"
      :context="context"
      no-series-title="Standalone books"
    />
  </Page>
</template>
