<script setup>
import { onMounted, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import IconLibrary from '~icons/lucide/library';
import IconPlus from '~icons/lucide/plus';
import LibraryDialog from '@/components/settings/LibraryDialog.vue';
import { useLiveHints } from '@/composables/useLiveHints.js';
import { useLibrariesStore } from '@/stores/libraries.js';
import { useSessionStore } from '@/stores/session.js';
import { libraryGridClasses } from '@/ui/book.js';
import Button from '@/ui/Button.vue';
import EmptyState from '@/ui/EmptyState.vue';
import ErrorState from '@/ui/ErrorState.vue';
import LibraryCard from '@/ui/LibraryCard.vue';
import LoadingState from '@/ui/LoadingState.vue';
import Page from '@/ui/Page.vue';
import PageHeader from '@/ui/PageHeader.vue';

// Every library the user can see, as cards that open its grid. Browse only: adding and
// editing libraries is in Settings. With exactly one library the router opens it
// instead (router.js), as the navigation does; when the page opened before the list was
// there (a cold start here, or just signed in) the router couldn't tell, so the page does
// it once the list has arrived.
const libraries = useLibrariesStore();
const session = useSessionStore();
const route = useRoute();
const router = useRouter();
const openedWithoutList = !libraries.loaded;
// Admins add the first library from the empty state.
const adding = ref(false);

const failed = ref(null);
const retrying = ref(false);

// The counts and covers change with scans, so they're fetched again on every visit and
// on every live-updates books hint, behind the ones already shown. (A libraries hint
// reloads the list from the app shell.)
async function load() {
  failed.value = null;
  try {
    await libraries.load();
    if (openedWithoutList && libraries.only && route.name === 'libraries') {
      router.replace({ name: 'library', params: { libraryId: libraries.only.id } });
    }
  } catch (e) {
    failed.value = e;
  }
}

async function retry() {
  retrying.value = true;
  await load();
  retrying.value = false;
}

onMounted(load);
useLiveHints((hint) => {
  if (hint.type === 'books') {
    libraries.load().catch(() => {});
  }
});
</script>

<template>
  <Page>
    <PageHeader title="Libraries">
      <template v-if="libraries.loaded && libraries.libraries.length" #meta>{{ libraries.libraries.length }} libraries</template>
    </PageHeader>
    <ErrorState v-if="failed && !libraries.loaded" title="Couldn’t load the libraries" :error="failed" :message="failed.message" :retrying="retrying" @retry="retry" />
    <LoadingState v-else-if="!libraries.loaded" kind="lines" />
    <EmptyState
      v-else-if="libraries.libraries.length === 0"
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
    <div v-else :class="libraryGridClasses">
      <LibraryCard
        v-for="library in libraries.libraries"
        :key="library.id"
        :to="`/libraries/${library.id}`"
        :name="library.name"
        :type="library.type"
        :count="library.bookCount ?? 0"
        :covers="library.coverUrls ?? []"
      />
    </div>
    <LibraryDialog v-if="session.isAdmin" v-model:open="adding" @saved="libraries.load()" />
  </Page>
</template>
