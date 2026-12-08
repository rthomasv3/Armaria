import { defineStore } from 'pinia';
import { ref } from 'vue';

// Whether the global search dialog is open. The header's search box and the phone's
// Search tab open it; GlobalSearch (in the app shell) is the dialog.
export const useSearchStore = defineStore('search', () => {
  const open = ref(false);
  return { open };
});
