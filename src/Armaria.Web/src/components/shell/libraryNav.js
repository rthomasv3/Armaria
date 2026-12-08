import { computed } from 'vue';
import { useLibrariesStore } from '@/stores/libraries.js';

// The smart library item, shared by the sidebar and the bottom bar: with exactly one
// library it says "Library" and opens it; otherwise "Libraries" opens the list.
export function useLibraryNav() {
  const libraries = useLibrariesStore();
  return computed(() =>
    libraries.only
      ? { label: 'Library', to: `/libraries/${libraries.only.id}` }
      : { label: 'Libraries', to: '/libraries' },
  );
}
