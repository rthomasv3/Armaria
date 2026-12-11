import { createRouter, createWebHistory } from 'vue-router';
import { enteredEntry, rememberScroll, resetContentReady, savedScroll, scrollToTop, whenContentReady } from './scroll.js';
import { useLibrariesStore } from './stores/libraries.js';
import { useSessionStore } from './stores/session.js';
import { followRouter } from './stores/trail.js';
import { followOverlays } from './ui/backCloses.js';

// With exactly one library there's nothing to pick: /libraries opens it (the navigation
// does the same). Going by the list as it is: the page never waits on the server to open,
// and when the list isn't there yet (a cold start on /libraries, or just signed in) the
// page does this itself once it arrives (LibrariesPage).
function onlyLibrary() {
  const libraries = useLibrariesStore();
  return libraries.loaded && libraries.only ? { name: 'library', params: { libraryId: libraries.only.id }, replace: true } : true;
}

// Settings' admin tabs (Libraries, Users, Logs; meta.admin): anyone else lands on Settings
// itself (and SettingsPage sends an admin who's just been made a user there too).
function adminOnly() {
  return useSessionStore().isAdmin ? true : { name: 'settings', replace: true };
}

// /settings is the list of tabs below 64rem (phones, tablets); from there up the tabs sit
// beside the content, so it opens the first one (Account).
function settingsIndex() {
  return window.matchMedia('(width >= 64rem)').matches ? { name: 'settings-account', replace: true } : true;
}

// Pages are lazy-loaded, one chunk each.
//   meta.shell   shown inside the app frame (sidebar, header, bottom bar)
//   meta.public  reachable signed out (sign-in, setup)
//   meta.title   the browser tab's title
//   meta.waitForContent  Back waits for the page's data before restoring the scroll (scroll.js)
const routes = [
  { path: '/sign-in', name: 'sign-in', component: () => import('./pages/SignInPage.vue'), meta: { public: true, title: 'Sign in' } },
  { path: '/setup', name: 'setup', component: () => import('./pages/SetupPage.vue'), meta: { public: true, title: 'Set up' } },
  { path: '/', name: 'home', component: () => import('./pages/HomePage.vue'), meta: { shell: true, waitForContent: true } },
  {
    path: '/libraries',
    name: 'libraries',
    component: () => import('./pages/LibrariesPage.vue'),
    meta: { shell: true, title: 'Libraries' },
    beforeEnter: onlyLibrary,
  },
  { path: '/libraries/:libraryId', name: 'library', component: () => import('./pages/LibraryPage.vue'), meta: { shell: true, waitForContent: true } },
  { path: '/downloads', name: 'downloads', component: () => import('./pages/DownloadsPage.vue'), meta: { shell: true, title: 'Downloads' } },
  { path: '/books/:bookId', name: 'book', component: () => import('./pages/BookPage.vue'), meta: { shell: true, waitForContent: true } },
  // The reader: full screen, outside the frame. ?edition= and ?file= pick what opens.
  { path: '/books/:bookId/read', name: 'read', component: () => import('./pages/ReaderPage.vue') },
  { path: '/authors/:authorId', name: 'author', component: () => import('./pages/AuthorPage.vue'), meta: { shell: true, waitForContent: true } },
  { path: '/series/:seriesId', name: 'series', component: () => import('./pages/SeriesPage.vue'), meta: { shell: true, waitForContent: true } },
  {
    path: '/settings',
    component: () => import('./pages/SettingsPage.vue'),
    meta: { shell: true, title: 'Settings' },
    children: [
      { path: '', name: 'settings', component: () => import('./pages/settings/SettingsIndex.vue'), beforeEnter: settingsIndex },
      { path: 'account', name: 'settings-account', component: () => import('./pages/settings/AccountSettings.vue'), meta: { title: 'Account' } },
      { path: 'devices', name: 'settings-devices', component: () => import('./pages/settings/DevicesSettings.vue'), meta: { title: 'Devices' } },
      {
        path: 'libraries',
        name: 'settings-libraries',
        component: () => import('./pages/settings/LibrariesSettings.vue'),
        meta: { title: 'Libraries', admin: true },
        beforeEnter: adminOnly,
      },
      {
        path: 'users',
        name: 'settings-users',
        component: () => import('./pages/settings/UsersSettings.vue'),
        meta: { title: 'Users', admin: true },
        beforeEnter: adminOnly,
      },
      // One user. meta.back: the page's back arrow goes to the list; its title is the username.
      {
        path: 'users/:userId',
        name: 'settings-user',
        component: () => import('./pages/settings/UserSettings.vue'),
        meta: { title: 'User', admin: true, back: 'settings-users' },
        beforeEnter: adminOnly,
      },
      {
        path: 'logs',
        name: 'settings-logs',
        component: () => import('./pages/settings/LogsSettings.vue'),
        // Log lines use all the width there is (other tabs keep a reading width).
        meta: { title: 'Logs', admin: true, wide: true },
        beforeEnter: adminOnly,
      },
      { path: 'about', name: 'settings-about', component: () => import('./pages/settings/AboutSettings.vue'), meta: { title: 'About' } },
    ],
  },
  { path: '/:path(.*)*', name: 'not-found', component: () => import('./pages/NotFoundPage.vue'), meta: { shell: true, title: 'Not found' } },
];

// The component gallery is development only: import.meta.env.DEV is false in a
// production build, so the route and its chunk are left out.
if (import.meta.env.DEV) {
  routes.unshift({ path: '/gallery', component: () => import('./dev/GalleryPage.vue'), meta: { dev: true, title: 'Gallery' } });
}

export const router = createRouter({
  history: createWebHistory(),
  routes,
  // Back and forward return to where the page was scrolled; new pages start at the top.
  // The scrolling is done here (scroll.js), since on wide screens it's the content area
  // that scrolls, not the window the router knows about.
  scrollBehavior: async (to, from, savedPosition) => {
    const back = savedPosition !== null;
    if (back && to.meta.waitForContent) {
      await whenContentReady();
    }
    scrollToTop(back ? savedScroll() : 0);
    return false;
  },
});

// Back closes an open dialog or panel; going to another page closes them first.
followOverlays(router);

// Only same-app paths are followed after sign-in (never another site).
export function safeRedirect(value) {
  return typeof value === 'string' && value.startsWith('/') && !value.startsWith('//') ? value : '/';
}

// Signed out: sign-in (or setup on a fresh server), coming back here afterwards.
// Signed in: sign-in and setup go home.
router.beforeEach(async (to, from) => {
  rememberScroll();
  if (to.path !== from.path) {
    resetContentReady();
  }
  if (to.meta.dev) {
    return true;
  }
  const session = useSessionStore();
  try {
    await session.ensureLoaded();
  } catch {
    // The server didn't answer; App.vue shows the error with a retry.
    return true;
  }

  if (session.user) {
    // Opened with no network (as the remembered user): Home can't load, Downloads can.
    // (When the server turns out to be unreachable a moment later, App.vue does the same.)
    if (session.offline && from.matched.length === 0 && to.name === 'home') {
      return { name: 'downloads', replace: true };
    }
    return to.meta.public ? safeRedirect(to.query.redirect) : true;
  }
  if (session.setupRequired) {
    return to.name === 'setup' ? true : { name: 'setup' };
  }
  if (to.name === 'sign-in') {
    return true;
  }
  return { name: 'sign-in', query: to.fullPath === '/' || to.name === 'setup' ? {} : { redirect: to.fullPath } };
});

followRouter(router);

// Whether the app is still on the page it opened on (nothing has been navigated to since).
let arrivals = 0;
router.afterEach((to, from, failure) => {
  if (!failure) {
    arrivals++;
  }
});

export function onFirstPage() {
  return arrivals <= 1;
}

// The tab title, on going to another page (a page named from its data sets it again, through
// usePageTitle); the same page with another query (a grid's sort) keeps its name.
router.afterEach((to, from, failure) => {
  enteredEntry();
  if (!failure && (to.path !== from.path || from.matched.length === 0)) {
    document.title = to.meta.title ? `${to.meta.title} · Armaria` : 'Armaria';
  }
});
