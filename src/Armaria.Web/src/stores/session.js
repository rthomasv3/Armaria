import { defineStore } from 'pinia';
import { computed, ref } from 'vue';
import { isSetupRequired } from '@/api/setup.js';
import { sessionEnded } from '@/api/client.js';
import { getCurrentSession, signOut as deleteSession } from '@/api/sessions.js';

// The last user signed in on this device ({ id, username, role }), so the app can start as
// them when the server can't be reached. Forgotten
// when the session ends (signed out, or a 401).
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

// Who's signed in on this device. Loaded once at startup (the router waits for it);
// when nobody is, whether the server still needs its first-run setup. When the server
// can't be reached at startup, the remembered user is signed in `offline` (a session with
// only its user), and the session is checked for real once the server answers (`refresh`,
// on the live connection opening).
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

  async function load() {
    loadError.value = null;
    try {
      const current = await getCurrentSession();
      setupRequired.value = current ? false : await isSetupRequired();
      confirmed(current);
      loaded.value = true;
    } catch (e) {
      const user = e.unreachable ? remembered() : null;
      if (user) {
        session.value = { user };
        offline.value = true;
        loaded.value = true;
        return;
      }
      loadError.value = e;
      throw e;
    }
  }

  // Loads on first use; later calls reuse it. A failed load can be retried.
  function ensureLoaded() {
    if (loaded.value) {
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

  // Who's signed in, fetched again: an admin renamed this user or changed their role (an
  // 'account' hint), or the live connection dropped, which is how being deleted or having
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
