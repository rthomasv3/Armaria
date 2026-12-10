import { defineStore } from 'pinia';
import { ref } from 'vue';

// The upload dialog: opened from a library's page (into that library) or from "Add a file"
// on a book's page (for that book). UploadDialog (in the app shell) draws it.
export const useUploadStore = defineStore('upload', () => {
  // { libraryId, book: null | { id, title }, edition: null | a name to start with }
  const request = ref(null);

  function open({ libraryId, book = null, edition = null }) {
    request.value = { libraryId, book, edition };
  }

  function close() {
    request.value = null;
  }

  return { request, open, close };
});
