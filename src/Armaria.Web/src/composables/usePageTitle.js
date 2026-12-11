import { onBeforeUnmount, watch } from 'vue';
import { useRoute } from 'vue-router';
import { useTrailStore } from '@/stores/trail.js';

// The name of a page whose name comes from data (a library, a book): the browser tab's
// title ("Mistborn · Armaria") and the page's step in the trail (the header), once
// `title` (a getter) has a value; when it has none again, both go back to having no name.
// Routes with a fixed name use meta.title instead.
// Leaving the page puts back the plain tab title, unless the next route has already set
// its own (the router sets it before this page unmounts).
//
// `parents` (a getter of trail steps, e.g. libraryParents(id) and the series): where the
// page sits, for when it's reached with no trail to go on (a link, a refresh, search).
// When it has none again (the page's data is gone), a natural trail loses them.
export function usePageTitle(title, { parents } = {}) {
  const trail = useTrailStore();
  // The route as it is when the data arrives: a page reused for another book (the next
  // volume) names the new one.
  const route = useRoute();
  let mine = null;
  watch(
    title,
    (value) => {
      if (value) {
        mine = `${value} · Armaria`;
        document.title = mine;
        trail.setTitle(route.path, value);
      } else if (mine !== null) {
        // What the page showed is gone (removed, or no longer this user's to see): its
        // name goes from the tab and the header too.
        if (document.title === mine) {
          document.title = 'Armaria';
        }
        mine = null;
        trail.setTitle(route.path, '');
      }
    },
    { immediate: true },
  );
  if (parents) {
    watch(
      parents,
      (steps, before) => {
        if (steps) {
          trail.setParents(route.path, steps);
        } else if (before) {
          // What the page showed is gone: so are the steps that led to it.
          trail.dropParents(route.path);
        }
      },
      { immediate: true },
    );
  }
  // The trail was started again (a library this user could see is gone): what the page
  // still has, it reports again.
  watch(
    () => trail.restarts,
    () => {
      const value = title();
      if (value) {
        trail.setTitle(route.path, value);
      }
      const steps = parents?.();
      if (steps) {
        trail.setParents(route.path, steps);
      }
    },
  );
  onBeforeUnmount(() => {
    if (mine === null || document.title === mine) {
      document.title = 'Armaria';
    }
  });
}
