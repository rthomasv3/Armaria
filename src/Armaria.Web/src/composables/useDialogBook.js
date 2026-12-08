import { computed, ref, shallowRef, watch } from 'vue';
import { getBook } from '@/api/books.js';
import { editionOptions } from '@/components/books/editing.js';

// The book a dialog works on, loaded each time the dialog opens (a card only knows the
// book's id). The dialog starts on `editionId` (the book page's edition) or the first one;
// `options` feeds the Edition select, shown only when there's more than one.
export function useDialogBook(open, bookId, startEditionId) {
  const book = shallowRef(null);
  const loading = ref(false);
  const error = ref(null);
  const editionId = ref(null);
  let current = 0;

  async function load() {
    const request = ++current;
    loading.value = true;
    error.value = null;
    try {
      const result = await getBook(bookId());
      if (request === current) {
        book.value = result;
        const start = result.editions.find((e) => String(e.id) === String(startEditionId())) ?? result.editions[0];
        editionId.value = start ? String(start.id) : null;
      }
    } catch (e) {
      if (request === current) {
        error.value = e;
      }
    } finally {
      if (request === current) {
        loading.value = false;
      }
    }
  }

  watch(
    open,
    (value) => {
      if (value) {
        book.value = null;
        load();
      }
    },
    { immediate: true },
  );

  const edition = computed(() => book.value?.editions.find((e) => String(e.id) === editionId.value) ?? null);
  const options = computed(() => editionOptions(book.value?.editions ?? []));

  return { book, loading, error, reload: load, editionId, edition, options };
}
