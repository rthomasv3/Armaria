<script setup>
import { computed, provide, ref, watch } from 'vue';
import { RouterView, useRoute, useRouter } from 'vue-router';
import SettingsNav from '@/components/settings/SettingsNav.vue';
import { useSessionStore } from '@/stores/session.js';
import Page from '@/ui/Page.vue';
import PageHeader from '@/ui/PageHeader.vue';

// Settings: one page with side tabs. From 64rem up the tabs sit
// beside the open tab's content under a "Settings" header (below that, beside the app's
// own sidebar, the content would be squeezed to ~13rem on a tablet). Narrower, /settings
// is the list of tabs and a tab opens full-width. Getting back is the header's (the trail:
// "← Account" below 64rem goes to the list; "Settings › Users › alice" from there up).
// Each tab is a child route (/settings/account...), so Back and refresh keep it. A page
// under a tab (one user, under Users) names that tab in meta.back (its step in the trail)
// and names itself through the injected `settingsTitle` (a ref).
const route = useRoute();
const router = useRouter();
const session = useSessionStore();
const onIndex = computed(() => route.name === 'settings');
const pageTitle = ref(null);
provide('settingsTitle', pageTitle);
watch(
  () => route.fullPath,
  () => {
    pageTitle.value = null;
  },
);
const tabTitle = computed(() => (route.meta.back ? pageTitle.value : null) ?? route.meta.title);
// An admin made a user while on an admin tab: that tab isn't theirs any more.
watch(
  () => session.isAdmin,
  (admin) => {
    // Only someone still signed in: when the session ends, sign-in keeps this page as the
    // one to come back to.
    if (!admin && session.user && route.meta.admin) {
      router.replace({ name: 'settings' });
    }
  },
);
</script>

<template>
  <Page>
    <div :class="onIndex ? '' : 'hidden lg:block'">
      <PageHeader title="Settings" />
    </div>
    <h1 v-if="!onIndex" class="ellipsis text-title lg:hidden">{{ tabTitle }}</h1>

    <div class="flex gap-12">
      <div class="hidden w-52 shrink-0 lg:block">
        <SettingsNav />
      </div>
      <!-- A tab's rows and forms keep a reading width (Page spans the content area); one
           marked meta.wide (Logs) uses all of it. -->
      <div class="flex min-w-0 flex-1 flex-col gap-6" :class="route.meta.wide ? '' : 'max-w-152'">
        <h2 v-if="!onIndex" class="hidden ellipsis text-heading lg:block">{{ tabTitle }}</h2>
        <RouterView />
      </div>
    </div>
  </Page>
</template>
