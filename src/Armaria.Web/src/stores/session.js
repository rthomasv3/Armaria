import { defineStore } from 'pinia';
import { computed, ref } from 'vue';
import { isSetupRequired } from '@/api/setup.js';
import { sessionEnded } from '@/api/client.js';
import { getCurrentSession, signOut as deleteSession } from '@/api/sessions.js';

// The last user signed in on this device ({ id, username, role }), so the app can start as
// them at once, before the server has said the session is still good (and when it can't be
// reached at all). Forgotten when the session ends (signed out, or a 401).
const rememberedKey = 'armaria.lastUser';

function remembered() {
  try {
    const user = JSON.parse(localStorage.getItem(rememberedKey));
    return user && Number.isInteger(user.id) && typeof user.username === 'string' ? user : null;
  } catch {
    return null;
  }
}

function remember(user) {
  try {
    if (user) {
      localStorage.setItem(rememberedKey, JSON.stringify({ id: user.id, username: user.username, role: user.role }));
    } else {
      localStorage.removeItem(rememberedKey);
    }
  } catch {
    // Storage unavailable: starting offline just won't work.
  }
}

// Who's signed in on this device. Loaded once at startup (the router waits for it).
// - Someone is remembered: the app starts as them at once (a session with only its user),
//   so the frame and the page's loading state show while the session is checked in the
//   background. Still good: the full session replaces it. Gone: signed out, as a 401 does.
//   No answer (unreachable, or nothing within `firstCheckLimit`): `offline` is true, and
//   the session is checked for real once the server answers (`refresh`, on the live
//   connection opening). With no network at all it's `offline` from the start.
// - Nobody is remembered: the router waits for the server (App.vue shows a spinner if that
//   takes a moment); when nobody's signed in, also whether the server still needs its
//   first-run setup. No answer within the limit is `loadError`.
const firstCheckLimit = 8000;

export const useSessionStore = defineStore('session', () => {
  const session = ref(null);
  const setupRequired = ref(false);
  const loaded = ref(false);
  const loadError = ref(null);
  const offline = ref(false);
  let loading = null;

  const user = computed(() => session.value?.user ?? null);
  const isAdmin = computed(() => user.value?.role === 'admin');
  // May add files to libraries: an admin, or a user an admin switched it on for.
  const canUpload = computed(() => user.value?.canUpload === true);

  function confirmed(current) {
    session.value = current;
    offline.value = false;
    remember(current?.user ?? null);
  }

  // Nobody is remembered: wait for the server.
  // loadError stays through another try, so its message does (with a busy Try again), and
  // goes once the server has answered.
  async function load() {
    try {
      const current = await getCurrentSession({ timeout: firstCheckLimit });
      setupRequired.value = current ? false : await isSetupRequired({ timeout: firstCheckLimit });
      confirmed(current);
      loaded.value = true;
      loadError.value = null;
    } catch (e) {
      loadError.value = e;
      throw e;
    }
  }

  // Started as the remembered user: is their session still good? Anything that ended it
  // meanwhile (a 401 on a page's request, Sign out) wins.
  async function check() {
    try {
      const current = await getCurrentSession({ timeout: firstCheckLimit });
      if (!session.value) {
        return;
      }
      if (current) {
        confirmed(current);
      } else {
        // On a server that was set up afresh, the sign-in page would lead nowhere.
        setupRequired.value = await isSetupRequired({ timeout: firstCheckLimit }).catch(() => false);
        sessionEnded();
      }
    } catch (e) {
      if (e.unreachable && session.value) {
        offline.value = true;
      }
    }
  }

  // Loads on first use; later calls reuse it. A failed load can be retried.
  function ensureLoaded() {
    if (loaded.value) {
      return Promise.resolve();
    }
    const user = remembered();
    if (user) {
      session.value = { user };
      loaded.value = true;
      if (navigator.onLine === false) {
        // No network: nothing to ask. The live connection asks once there is one.
        offline.value = true;
      } else {
        check();
      }
      return Promise.resolve();
    }
    loading ??= load().finally(() => {
      loading = null;
    });
    return loading;
  }

  // After sign-in or setup: the server returned the new session.
  function signedIn(newSession) {
    confirmed(newSession);
    setupRequired.value = false;
    loaded.value = true;
  }

  // Who's signed in, fetched again: an admin changed this user (an 'account' hint), the
  // server answered at last after starting offline, or the live connection dropped, which is how being deleted or having
  // the password reset shows up. A session that's gone signs out as a 401 would; a server
  // that doesn't answer changes nothing.
  async function refresh() {
    if (!session.value) {
      return;
    }
    try {
      const current = await getCurrentSession();
      if (current) {
        confirmed(current);
      } else {
        sessionEnded();
      }
    } catch {
      // Unreachable: the live connection's retries catch up later.
    }
  }

  // The server ended the session (a 401), or the user signed out.
  function clear() {
    session.value = null;
    offline.value = false;
    remember(null);
  }

  // Only once the server has ended the session: a failed request (no connection) leaves
  // this device signed in and throws, rather than signing out here while the session stays
  // valid on the server.
  async function signOut() {
    await deleteSession();
    clear();
  }

  return { session, user, isAdmin, canUpload, setupRequired, loaded, loadError, offline, ensureLoaded, refresh, signedIn, clear, signOut };
});
