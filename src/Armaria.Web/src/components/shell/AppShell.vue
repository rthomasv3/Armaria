<script setup>
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import IconDownload from '~icons/lucide/download';
import IconHouse from '~icons/lucide/house';
import IconLibrary from '~icons/lucide/library';
import IconPanelLeftClose from '~icons/lucide/panel-left-close';
import IconPanelLeftOpen from '~icons/lucide/panel-left-open';
import IconSearch from '~icons/lucide/search';
import IconSettings from '~icons/lucide/settings';
import AppMark from '@/components/AppMark.vue';
import BookDialogs from '@/components/books/BookDialogs.vue';
import UploadDialog from '@/components/upload/UploadDialog.vue';
import { setScrollContainer } from '@/scroll.js';
import { useLibrariesStore } from '@/stores/libraries.js';
import { useLiveStore } from '@/stores/live.js';
import { useSearchStore } from '@/stores/search.js';
import { goToStep, useTrailStore } from '@/stores/trail.js';
import { useUploadStore } from '@/stores/upload.js';
import BackTitle from '@/ui/BackTitle.vue';
import Breadcrumbs from '@/ui/Breadcrumbs.vue';
import IconButton from '@/ui/IconButton.vue';
import NavItem from '@/ui/NavItem.vue';
import SearchButton from '@/ui/SearchButton.vue';
import TabBarItem from '@/ui/TabBarItem.vue';
import ThemeSwitch from '@/ui/ThemeSwitch.vue';
import AccountMenu from './AccountMenu.vue';
import GlobalSearch from './GlobalSearch.vue';
import { useLibraryNav } from './libraryNav.js';

// The app frame. Wide screens (768px and up): an L of sidebar and header in one color,
// the content flush in its corner with a hairline under the header. Phones: a header
// with the app name, a search icon and the account menu (which has Light / Dark there),
// and a bottom bar of four tabs. At every width only the content area scrolls,
// so its scrollbar starts under the header (scroll.js scrolls it for the router).
const libraries = useLibrariesStore();
const search = useSearchStore();
const uploads = useUploadStore();
const libraryNav = useLibraryNav();
const router = useRouter();

// The trail as the header shows it (and the sidebar and tab bar, which light the section
// it starts in: a book opened from Home is under Home): every step on wide screens (steps not named yet left
// out, except the page itself), the step before for the back arrow.
const trail = useTrailStore();
const crumbs = computed(() =>
  trail.steps
    .map((step, index) => ({ key: step.key, label: step.title, href: step.to, link: step.wideLink, step, last: index === trail.steps.length - 1 }))
    .filter((item) => item.label || item.last),
);
// No arrow to a step that's already on screen: from 64rem Settings' tabs sit beside the
// page (and /settings opens Account), so an Account page has nothing to go back to.
const tabsBeside = ref(false);
const tabsQuery = window.matchMedia('(width >= 64rem)');
const followTabs = () => (tabsBeside.value = tabsQuery.matches);
followTabs();
onMounted(() => tabsQuery.addEventListener('change', followTabs));
onBeforeUnmount(() => tabsQuery.removeEventListener('change', followTabs));
const backLabel = computed(() => {
  const previous = trail.previous;
  if (!previous || (previous.wideLink === false && tabsBeside.value)) {
    return null;
  }
  return `Back to ${previous.title || 'the previous page'}`;
});
function back() {
  goToStep(router, trail.previous);
}

// Collapsing the sidebar to icons is remembered on this device.
const collapsedKey = 'armaria.sidebarCollapsed';
const collapsed = ref(false);
try {
  collapsed.value = localStorage.getItem(collapsedKey) === 'true';
} catch {
  // Storage blocked: starts expanded.
}
watch(collapsed, (value) => {
  try {
    localStorage.setItem(collapsedKey, String(value));
  } catch {
    // See above.
  }
});

const content = ref(null);
onMounted(() => setScrollContainer(content.value));
onBeforeUnmount(() => setScrollContainer(null));

// A library added, edited or removed changes the navigation (Library / Libraries).
const live = useLiveStore();
let stopListening = null;
onMounted(() => {
  stopListening = live.subscribe((hint) => {
    if (hint.type === 'libraries' || hint.type === 'reconnected') {
      libraries.load().catch(() => {});
    }
  });
});
onBeforeUnmount(() => stopListening?.());

onMounted(() => {
  // The navigation needs the library count; a failure just leaves "Libraries".
  libraries.ensureLoaded().catch(() => {});
});
</script>

<template>
  <div class="shell bg-frame" :class="{ collapsed }">
    <nav class="sidebar hidden flex-col px-3 pb-4 md:flex" aria-label="Main">
      <div class="flex h-frame shrink-0 items-center" :class="collapsed ? 'justify-center' : 'px-2'">
        <AppMark :mark-only="collapsed" />
      </div>
      <div class="flex flex-col gap-0.5">
        <NavItem to="/" :active="trail.section === 'home'" :icon="IconHouse" label="Home" :collapsed="collapsed" />
        <NavItem :to="libraryNav.to" :active="trail.section === 'libraries'" :icon="IconLibrary" :label="libraryNav.label" :collapsed="collapsed" />
        <NavItem to="/downloads" :active="trail.section === 'downloads'" :icon="IconDownload" label="Downloads" :collapsed="collapsed" />
      </div>
      <div class="flex-1" />
      <NavItem to="/settings" :active="trail.section === 'settings'" :icon="IconSettings" label="Settings" :collapsed="collapsed" />
      <div class="mt-3 flex border-t border-seam pt-3" :class="collapsed ? 'justify-center' : ''">
        <IconButton
          :icon="collapsed ? IconPanelLeftOpen : IconPanelLeftClose"
          :label="collapsed ? 'Expand sidebar' : 'Collapse sidebar'"
          @click="collapsed = !collapsed"
        />
      </div>
    </nav>

    <div class="column flex min-w-0 flex-col">
      <!-- Its tools line up with the content's right edge; the trail starts near the
           sidebar, as a header's back arrow and title do, not at the content's edge. -->
      <header class="header flex items-center gap-4 border-b border-seam bg-frame px-4 md:pr-10">
        <!-- Where you are (the trail): breadcrumbs on desktops (80rem and up); phones and
             tablets (an iPad is 1024px or more across) get the page's name after a back
             arrow. A phone's top pages show the app's name instead. -->
        <div class="flex min-w-0 flex-1 items-center">
          <div class="flex min-w-0 md:hidden">
            <BackTitle v-if="trail.deeper" :title="trail.current.title" :back-label="backLabel" @back="back" />
            <AppMark v-else />
          </div>
          <div class="hidden min-w-0 md:flex xl:hidden">
            <BackTitle :title="trail.current?.title" :back-label="backLabel" @back="back" />
          </div>
          <div class="hidden min-w-0 xl:flex">
            <Breadcrumbs :items="crumbs" @go="(item) => goToStep(router, item.step)" />
          </div>
        </div>
        <!-- With the theme switch and account, one group of tools on the right. Under 64rem
             search is an icon (room for the page's name), and phones have Light / Dark in
             the account menu. -->
        <div class="hidden w-68 lg:block">
          <SearchButton size="sm" @select="search.open = true" />
        </div>
        <div class="hidden md:flex">
          <ThemeSwitch />
        </div>
        <IconButton class="lg:hidden" :icon="IconSearch" label="Search" @click="search.open = true" />
        <AccountMenu />
      </header>
      <main ref="content" class="content @container flex-1 bg-surface">
        <slot />
      </main>
    </div>

    <nav class="bottom-bar grid grid-cols-4 border-t border-seam bg-frame md:hidden" aria-label="Main">
      <TabBarItem to="/" :active="trail.section === 'home'" :icon="IconHouse" label="Home" />
      <TabBarItem :to="libraryNav.to" :active="trail.section === 'libraries'" :icon="IconLibrary" :label="libraryNav.label" />
      <TabBarItem to="/downloads" :active="trail.section === 'downloads'" :icon="IconDownload" label="Downloads" />
      <TabBarItem to="/settings" :active="trail.section === 'settings'" :icon="IconSettings" label="Settings" />
    </nav>

    <GlobalSearch />
    <BookDialogs />
    <UploadDialog v-if="uploads.request" :request="uploads.request" @close="uploads.close()" />
  </div>
</template>

<style scoped>
/* One screen tall at every width: the header stays put and only the content area
   scrolls, so its scrollbar starts under the header. Phones: header, content, bottom
   bar. Wide: the sidebar beside them (it scrolls on its own if it ever needs to). */
.shell {
  position: fixed;
  top: 0;
  right: 0;
  left: 0;
  display: grid;
  grid-template-columns: minmax(0, 1fr);
  grid-template-rows: minmax(0, 1fr) auto;
  height: 100dvh;
  overflow: hidden;
}

.column {
  min-height: 0;
}

.header {
  flex-shrink: 0;
  height: 3.5rem;
}

.content {
  min-height: 0;
  overflow-y: auto;
}

.bottom-bar {
  padding-bottom: env(safe-area-inset-bottom);
}

/* An installed iOS web app (26 and later) blurs whatever is under the status bar, about
   100pt down, so over the header too, unless a fixed or sticky element nearly the screen's
   width (and at most its height) sits at the top of the page; then it colours the status
   bar like that element instead (WebKit's top colour extension). So the frame is fixed
   (it's one screen in the frame color anyway), which covers the wide layout, where the
   header sits beside the sidebar; and on phones the header itself is fixed, full width and
   opaque, the shape known to work there. The column keeps the header's room. */
@media (width < 48rem) {
  .header {
    position: fixed;
    top: 0;
    right: 0;
    left: 0;
    z-index: 30;
    height: calc(3.5rem + env(safe-area-inset-top));
    padding-top: env(safe-area-inset-top);
  }

  .column {
    padding-top: calc(3.5rem + env(safe-area-inset-top));
  }
}

@media (width >= 48rem) {
  .shell {
    grid-template-columns: 13rem minmax(0, 1fr);
    grid-template-rows: minmax(0, 1fr);
  }

  .shell.collapsed {
    grid-template-columns: 4.25rem minmax(0, 1fr);
  }

  .sidebar {
    min-height: 0;
    overflow-y: auto;
  }

  .header {
    height: var(--spacing-frame);
  }
}
</style>
