import { createPinia } from 'pinia';
import { createApp } from 'vue';
import { setUnauthorizedHandler } from './api/client.js';
import App from './App.vue';
import { startErrorReports } from './errorReports.js';
import { router } from './router.js';
import { useLibrariesStore } from './stores/libraries.js';
import { useSessionStore } from './stores/session.js';
import { useThemeStore } from './stores/theme.js';
import './style.css';

const pinia = createPinia();
const app = createApp(App).use(pinia).use(router);

// What goes wrong from here on reaches the server's log (Settings → Logs).
startErrorReports({ app, router, pinia });

// Start following the system theme (and the saved pick) right away, not only once
// something on screen reads the store.
useThemeStore(pinia);

// The session ended on the server (expired, or signed out elsewhere): back to
// sign-in, returning to this page afterwards.
setUnauthorizedHandler(() => {
  const session = useSessionStore(pinia);
  if (!session.user) {
    return;
  }
  session.clear();
  useLibrariesStore(pinia).clear();
  const here = router.currentRoute.value;
  router.replace({ name: 'sign-in', query: here.meta.public ? {} : { redirect: here.fullPath } });
});

// The service worker keeps the app on the device (src/sw.js; built only, so not in
// development). Register it (which also checks for a newer version), and check again
// whenever the app comes back to the front. A new version downloads in the background and
// waits; the browser switches to it once every copy of the app is closed, so the next
// start is the new one. Settings -> About offers it at once ("Update now"). Nothing here
// switches versions: telling the new one to take over while this page is still loading
// stalls (Chromium only lets it take over once the old one has been idle a while, about
// 30 s), and a switch under a running page leaves that page on files the new version
// deletes.
function startServiceWorker() {
  if (!import.meta.env.PROD || !('serviceWorker' in navigator)) {
    return;
  }
  navigator.serviceWorker
    .register('/sw.js')
    .then((registration) => {
      document.addEventListener('visibilitychange', () => {
        if (document.visibilityState === 'visible') {
          registration.update().catch(() => {});
        }
      });
    })
    .catch(() => {
      // No service worker (a private window, an insecure origin): the app works online.
    });
}

startServiceWorker();
app.mount('#app');
