<script setup>
import { computed, ref, watch } from 'vue';
import { useRoute } from 'vue-router';
import IconUpload from '~icons/lucide/upload';
import { getLibraryFacets } from '@/api/libraries.js';
import BookBrowser from '@/components/books/BookBrowser.vue';
import ComicSeriesBrowser from '@/components/books/ComicSeriesBrowser.vue';
import { libraryContext } from '@/components/books/browseView.js';
import { useLiveHints } from '@/composables/useLiveHints.js';
import { usePageTitle } from '@/composables/usePageTitle.js';
import { useLibrariesStore } from '@/stores/libraries.js';
import { useSessionStore } from '@/stores/session.js';
import { useUploadStore } from '@/stores/upload.js';
import Button from '@/ui/Button.vue';
import IconButton from '@/ui/IconButton.vue';
import EmptyState from '@/ui/EmptyState.vue';
import ErrorState from '@/ui/ErrorState.vue';
import LoadingState from '@/ui/LoadingState.vue';
import Page from '@/ui/Page.vue';

// One library's books, with genre and tag filters from its facets; a Comics library's
// series as tiles. Users who may upload get Upload right after the title.
const route = useRoute();
const libraries = useLibrariesStore();
const session = useSessionStore();
const uploads = useUploadStore();
const library = computed(() => libraries.byId(route.params.libraryId));
usePageTitle(() => library.value?.name);

const facets = ref(null);

async function loadFacets(id) {
  try {
    const result = await getLibraryFacets(id);
    if (library.value?.id === id) {
      facets.value = result;
    }
  } catch {
    // The filters just stay hidden (or as they were); the grid works without them.
  }
}

watch(
  () => library.value?.id,
  (id) => {
    facets.value = null;
    if (id !== undefined) {
      loadFacets(id);
    }
  },
  { immediate: true },
);

// Scans and edits bring new genres and tags.
useLiveHints((hint) => {
  if ((hint.type === 'books' || hint.type === 'reconnected') && library.value) {
    loadFacets(library.value.id);
  }
});
</script>

<template>
  <Page>
    <ErrorState
      v-if="!libraries.loaded && libraries.error"
      title="Couldn’t load this library"
      :error="libraries.error"
      :message="libraries.error.message"
      @retry="libraries.load().catch(() => {})"
    />
    <LoadingState v-else-if="!libraries.loaded" kind="grid" />
    <ComicSeriesBrowser v-else-if="library?.type === 'comics'" :library="library" :facets="facets">
      <template v-if="session.canUpload" #beside>
        <IconButton :icon="IconUpload" label="Upload" variant="secondary" @click="uploads.open({ libraryId: library.id })" />
      </template>
    </ComicSeriesBrowser>
    <BookBrowser
      v-else-if="library"
      :title="library.name"
      :scope="{ libraryId: library.id }"
      :context="libraryContext"
      :facets="facets"
      empty-message="Books in this library’s folder show up here once they’re found."
    >
      <template v-if="session.canUpload" #beside>
        <IconButton :icon="IconUpload" label="Upload" variant="secondary" @click="uploads.open({ libraryId: library.id })" />
      </template>
    </BookBrowser>
    <EmptyState v-else title="This library doesn’t exist" message="It may have been removed.">
      <template #action>
        <Button to="/libraries">See all libraries</Button>
      </template>
    </EmptyState>
  </Page>
</template>
