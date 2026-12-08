import { readonly, ref } from 'vue';

// Whether the browser says it has a network connection (`navigator.onLine`, kept up to date
// by its online / offline events). "Online" only means a network: the server can still be
// down, which only a failed request shows (an ApiError's `unreachable`). Use it to word
// things ("You're offline") and to hold back actions that can't work without one.
const state = ref(typeof navigator === 'undefined' ? true : navigator.onLine);

if (typeof window !== 'undefined') {
  window.addEventListener('online', () => (state.value = true));
  window.addEventListener('offline', () => (state.value = false));
}

export const online = readonly(state);
