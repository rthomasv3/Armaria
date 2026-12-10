<script setup>
import { ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import AppShell from '@/components/shell/AppShell.vue';
import { forgetListings } from '@/composables/useBookListing.js';
import { useDownloadsStore } from '@/stores/downloads.js';
import { useLibrariesStore } from '@/stores/libraries.js';
import { useLiveStore } from '@/stores/live.js';
import { useProgressQueueStore } from '@/stores/progressQueue.js';
import { useSessionStore } from '@/stores/session.js';
import ErrorState from '@/ui/ErrorState.vue';
import UiProvider from '@/ui/UiProvider.vue';

const route = useRoute();
const router = useRouter();
const session = useSessionStore();

// The live-updates connection runs while someone's signed in, inside the app shell and
// in the reader alike.
// So do the downloads (stores/downloads.js) and the reading changes waiting to be sent
// (stores/progressQueue.js), for whoever is signed in.
const live = useLiveStore();
const downloads = useDownloadsStore();
const queue = useProgressQueueStore();
const libraries = useLibrariesStore();
watch(
  () => session.user?.id,
  (userId) => {
    // Listings kept for Back belong to whoever was signed in.
    forgetListings();
    if (userId) {
      live.start();
      downloads.start(userId);
      queue.start(userId);
    } else {
      live.stop();
      downloads.stop();
      queue.stop();
    }
  },
  { immediate: true },
);

// What this user can see changed (a library added, edited or removed, or an admin changed
// which libraries they see: 'reconnected'), on whatever page they are, the reader too: the
// library list is fetched again (the navigation, the library pages), and listings kept
// for Back are forgotten, so a page gone back to is fetched as it is now.
live.subscribe((hint) => {
  if (hint.type === 'libraries' || hint.type === 'reconnected') {
    forgetListings();
    if (session.user) {
      libraries.load().catch(() => {});
    }
  }
});

// The server didn't answer the first session check: say so, and try again on request.
const retrying = ref(false);
async function retry() {
  retrying.value = true;
  try {
    await session.ensureLoaded();
    await router.replace(route.fullPath);
  } catch {
    // Still down; the error stays on screen.
  } finally {
    retrying.value = false;
  }
}
</script>

<template>
  <UiProvider>
    <main v-if="session.loadError && !route.meta.dev" class="grid min-h-dvh place-items-center bg-surface">
      <ErrorState
        title="Can’t reach the Armaria server"
        message="Check that the server is running, then try again."
        :retrying="retrying"
        @retry="retry"
      />
    </main>
    <AppShell v-else-if="route.meta.shell">
      <RouterView />
    </AppShell>
    <RouterView v-else />
  </UiProvider>
</template>
