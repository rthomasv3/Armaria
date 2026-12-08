import { ref, shallowRef, watch } from 'vue';

// One thing fetched by id (a book, an author, a series), refetched when the id changes.
//   data       the response, or null
//   loading    true until the first answer for this id
//   notFound   the server said 404 (gone, or not visible to this user)
//   error      any other failure; reload() tries again
//   refresh()  fetches it again behind what's shown (a live-updates hint): a 404 still
//              shows as notFound, other failures keep the data on screen
export function useResource(id, fetch) {
  const data = shallowRef(null);
  const loading = ref(true);
  const notFound = ref(false);
  const error = ref(null);
  let current = 0;

  async function load(quiet = false) {
    const request = ++current;
    const value = id();
    if (!quiet) {
      loading.value = data.value === null || String(data.value.id) !== String(value);
      notFound.value = false;
      error.value = null;
    }
    try {
      const result = await fetch(value);
      if (request === current) {
        data.value = result;
        notFound.value = false;
        error.value = null;
      }
    } catch (e) {
      if (request === current && (!quiet || e.status === 404)) {
        data.value = null;
        if (e.status === 404) {
          notFound.value = true;
        } else {
          error.value = e;
        }
      }
    } finally {
      if (request === current) {
        loading.value = false;
      }
    }
  }

  watch(id, () => load(), { immediate: true });

  return { data, loading, notFound, error, reload: () => load(), refresh: () => load(true) };
}
