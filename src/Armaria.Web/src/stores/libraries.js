import { defineStore } from 'pinia';
import { computed, ref } from 'vue';
import { listLibraries } from '@/api/libraries.js';

// The libraries this user can see: [{ id, name, type }]. The navigation needs them
// (one library: "Library" opens it; several: "Libraries" opens the list).
export const useLibrariesStore = defineStore('libraries', () => {
  const libraries = ref([]);
  const loaded = ref(false);
  // The last load's failure (null once one succeeds), for pages that wait on the list.
  const error = ref(null);

  const only = computed(() => (libraries.value.length === 1 ? libraries.value[0] : null));

  async function load() {
    try {
      libraries.value = await listLibraries();
      loaded.value = true;
      error.value = null;
    } catch (e) {
      error.value = e;
      throw e;
    }
  }

  function ensureLoaded() {
    return loaded.value ? Promise.resolve() : load();
  }

  function byId(id) {
    return libraries.value.find((library) => String(library.id) === String(id)) ?? null;
  }

  // Signed out: the next user may see different libraries.
  function clear() {
    libraries.value = [];
    loaded.value = false;
    error.value = null;
  }

  return { libraries, loaded, error, only, load, ensureLoaded, byId, clear };
});
