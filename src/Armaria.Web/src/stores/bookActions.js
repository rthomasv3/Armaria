import { defineStore } from 'pinia';
import { ref, shallowRef } from 'vue';

// The book dialogs (Edit metadata, Identify, Change cover, Refresh metadata, and Mark as
// unread's confirmation), opened from
// a book page or any card's menu. One is open at a time; BookDialogs (in the app shell)
// draws it. `changed` is the last book a dialog saved, so a page showing it can update.
export const useBookActionsStore = defineStore('bookActions', () => {
  // { kind: 'edit' | 'identify' | 'cover' | 'refresh' | 'unread', bookId, editionId (null = the first) }
  const dialog = ref(null);
  const changed = shallowRef(null);

  function open(kind, bookId, editionId = null) {
    dialog.value = { kind, bookId, editionId };
  }

  function close() {
    dialog.value = null;
  }

  function saved(book) {
    changed.value = book;
  }

  return { dialog, changed, open, close, saved };
});
