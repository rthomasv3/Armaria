<script setup>
import { computed, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import AppShell from '@/components/shell/AppShell.vue';
import { forgetKept } from '@/composables/kept.js';
import { onFirstPage } from '@/router.js';
import { useDownloadsStore } from '@/stores/downloads.js';
import { useLibrariesStore } from '@/stores/libraries.js';
import { useLiveStore } from '@/stores/live.js';
import { useProgressQueueStore } from '@/stores/progressQueue.js';
import { useSessionStore } from '@/stores/session.js';
import { forgetTrails, useTrailStore } from '@/stores/trail.js';
import ErrorState from '@/ui/ErrorState.vue';
import Spinner from '@/ui/Spinner.vue';
import UiProvider from '@/ui/UiProvider.vue';

const route = useRoute();
const router = useRouter();
const session = useSessionStore();

// Nobody is remembered on this device, so there's no page to show until the server says
// who's signed in (sign-in, setup or Home): a spinner, once the wait has lasted a moment (a
// quick answer shows nothing). Someone remembered gets the frame at once instead
// (stores/session.js).
const spinnerDelay = 350;
const slow = ref(false);
setTimeout(() => (slow.value = true), spinnerDelay);
const waiting = computed(() => slow.value && !session.loaded && !route.meta.dev);

// Started as the remembered person and the server turned out to be unreachable: Home can't
// load, Downloads can. Only while they're still on Home, the page the app opened on.
watch(
  () => session.offline,
  async (offline) => {
    if (offline) {
      await router.isReady();
      if (session.offline && route.name === 'home' && onFirstPage()) {
        router.replace({ name: 'downloads' });
      }
    }
  },
);

// The live-updates connection runs while someone's signed in, inside the app shell and
// in the reader alike.
// So do the downloads (stores/downloads.js) and the reading changes waiting to be sent
// (stores/progressQueue.js), for whoever is signed in.
const live = useLiveStore();
const downloads = useDownloadsStore();
const queue = useProgressQueueStore();
const libraries = useLibrariesStore();
const trail = useTrailStore();
watch(
  () => session.user?.id,
  (userId, before) => {
    // What pages kept for Back belongs to whoever was signed in.
    forgetKept();
    // So do the header's trails, which name what they could see. Forgotten as that user
    // goes, not as the next one arrives: by then the trail may be the new user's first.
    if (before) {
      trail.clear();
    }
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
// library list is fetched again (the navigation, the library pages), and what pages kept
// for Back (listings, Home's rows) is forgotten, so a page gone back to is fetched as it is
// now.
live.subscribe((hint) => {
  if (hint.type === 'libraries' || hint.type === 'reconnected') {
    forgetKept();
    if (session.user) {
      libraries.load().catch(() => {});
    }
  }
});

// A library this user could see is gone from the list (removed, or taken from them): the
// header's trails may name it and what was in it, so they're forgotten, and the page on
// screen starts again from its natural trail. Watching the list, not the hints: a phone
// gets 'reconnected' every time the app comes back to the front, mostly with nothing changed.
watch(
  () => libraries.libraries,
  (now, before) => {
    if (libraries.loaded && before.some((was) => !now.some((library) => library.id === was.id))) {
      forgetTrails();
    }
  },
);

// The server didn't answer the first session check: say so, and try again on request.
const retrying = ref(false);
async function retry() {
  retrying.value = true;
  try {
    await session.ensureLoaded();
    // The same address again, so forced: the router's check then sends someone who isn't
    // signed in to sign-in (it lets a repeat of the current page through unchecked).
    await router.replace({ path: route.path, query: route.query, hash: route.hash, force: true });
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
    <main v-else-if="waiting" class="grid min-h-dvh place-items-center bg-surface">
      <Spinner />
    </main>
    <AppShell v-else-if="route.meta.shell">
      <RouterView />
    </AppShell>
    <RouterView v-else />
  </UiProvider>
</template>
