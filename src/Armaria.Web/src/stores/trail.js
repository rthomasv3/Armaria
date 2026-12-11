import { defineStore } from 'pinia';
import { computed, ref, shallowRef } from 'vue';
import { useLibrariesStore } from './libraries.js';

// The trail: where you are and the steps that led there, one per
// history entry. The header shows it as breadcrumbs on wide screens and as "← Title" on
// smaller ones, where the arrow goes one step back along it. A step is
// { key (the page's path), to (where a click goes, with its query), title, wideLink }.
//
// Keeping it (followRouter, after every navigation):
//   - the top pages start a trail: Home, Libraries (or the only library), Downloads; and
//     Settings always has its own: Settings › a tab (› one user, under Users);
//   - going to a new page adds it at the end;
//   - going to a page already in the trail cuts it back to there, so book → its series →
//     the book again never loops or grows;
//   - with no trail to go on (opened from a link, a cold start, a refresh) or arriving
//     from search (markJump; search isn't going deeper), the page gets its natural trail:
//     its parents, which the page reports once it has its data (setParents);
//   - Back / Forward bring back the trail that entry had.
// The trails name what whoever was signed in could see, so they're all forgotten when the
// signed-in user changes (clear, from App.vue), and when a library they could see is gone
// (forgetTrails, from App.vue): the page on screen then starts again from its natural trail.
// Titles come from the route's meta.title, or from the page once its data is there
// (setTitle, through usePageTitle).
export const useTrailStore = defineStore('trail', () => {
  const steps = shallowRef([]);
  // Whether the current trail is a natural one, which the page's parents fill in.
  let natural = false;
  let position = null;
  const entries = new Map();
  // Goes up when the trail on screen was started again: pages report their name and
  // parents once more (usePageTitle).
  const restarts = ref(0);

  const deeper = computed(() => steps.value.length > 1);
  const current = computed(() => steps.value.at(-1) ?? null);
  const previous = computed(() => (deeper.value ? steps.value.at(-2) : null));
  // The part of the app the trail starts in, lit in the sidebar and tab bar: 'home',
  // 'libraries' (the list or a library), 'downloads', 'settings', or null (Not found).
  const section = computed(() => {
    const root = steps.value[0]?.key;
    if (root === '/') {
      return 'home';
    }
    return ['libraries', 'downloads', 'settings'].find((name) => root === `/${name}` || root?.startsWith(`/${name}/`)) ?? null;
  });

  function save() {
    if (position !== null) {
      entries.set(position, { steps: steps.value, natural });
    }
  }

  function show(next, isNatural) {
    steps.value = next;
    natural = isNatural;
    save();
  }

  // The page with this path is named `title` (ignored once the trail has moved on).
  function setTitle(key, title) {
    const last = steps.value.at(-1);
    if (last?.key === key && last.title !== title) {
      show([...steps.value.slice(0, -1), { ...last, title }], natural);
    }
  }

  // The page with this path sits under these steps (book: its library, then its series).
  // Only a natural trail takes them; one walked there keeps its own.
  function setParents(key, parents) {
    const last = steps.value.at(-1);
    if (natural && last?.key === key) {
      show([...parents.filter((step) => step.key !== key), last], true);
    }
  }

  // The page with this path has no parents to report any more (what it showed is gone):
  // a natural trail goes back to how it started.
  function dropParents(key) {
    const last = steps.value.at(-1);
    if (natural && last?.key === key && steps.value.length > 1) {
      show([librariesRoot(), last], true);
    }
  }

  // Forgets every trail: the one on screen and each history entry's. The next page gets
  // its natural trail, as on a cold start.
  function clear() {
    entries.clear();
    steps.value = [];
    natural = false;
  }

  // Forgets every trail, and gives the page on screen this one to start again from.
  function restart(next, isNatural) {
    entries.clear();
    show(next, isNatural);
    restarts.value += 1;
  }

  return {
    steps,
    deeper,
    current,
    previous,
    section,
    entries,
    restarts,
    show,
    setTitle,
    setParents,
    dropParents,
    clear,
    restart,
    setPosition: (p) => (position = p),
  };
});

const libraryStep = (library) => ({ key: `/libraries/${library.id}`, to: `/libraries/${library.id}`, title: library.name });

// The top of the library section: Libraries, or the only library when there's just one.
export function librariesRoot() {
  const only = useLibrariesStore().only;
  return only ? libraryStep(only) : { key: '/libraries', to: '/libraries', title: 'Libraries' };
}

// The steps down to a library: Libraries › Big Books (or just the only library).
export function libraryParents(libraryId) {
  const libraries = useLibrariesStore();
  if (libraries.only) {
    return [libraryStep(libraries.only)];
  }
  const library = libraries.byId(libraryId);
  return [librariesRoot(), ...(library ? [libraryStep(library)] : [])];
}

let popped = false;
let jumping = false;
let lastPosition = null;
let followed = null;

// Forgets every trail, as clear does, without leaving the page on screen bare: it gets the
// trail it would have after a refresh (its fixed or natural one), and names itself again.
export function forgetTrails() {
  const trail = useTrailStore();
  const route = followed?.currentRoute.value;
  if (!route?.meta.shell) {
    trail.clear();
    return;
  }
  const fixed = fixedTrail(followed, route);
  trail.restart(fixed ?? [librariesRoot(), { key: route.path, to: route.fullPath, title: route.meta.title ?? '' }], !fixed);
}

// The next navigation is a jump (a search result): the page gets its natural trail.
export function markJump() {
  jumping = true;
}

// Keeps the trail as the router moves (call once, with the router).
export function followRouter(router) {
  followed = router;
  router.options.history.listen(() => {
    popped = true;
  });

  router.afterEach((to, from, failure) => {
    const wasPopped = popped;
    const wasJump = jumping;
    popped = false;
    jumping = false;
    if (failure) {
      return;
    }
    const trail = useTrailStore();
    const position = history.state?.position ?? null;
    const replaced = !wasPopped && position !== null && trail.entries.size > 0 && position === lastPosition;
    lastPosition = position;
    trail.setPosition(position);

    // Outside the frame (the reader): the trail stays as it was, ready for coming back.
    if (!to.meta.shell) {
      trail.show(trail.steps, false);
      return;
    }

    const saved = wasPopped ? trail.entries.get(position) : null;
    if (saved) {
      trail.show(saved.steps, saved.natural);
      return;
    }
    const fixed = fixedTrail(router, to);
    if (fixed) {
      trail.show(fixed, false);
      return;
    }
    const step = { key: to.path, to: to.fullPath, title: to.meta.title ?? '' };
    if (wasPopped || wasJump || from.matched.length === 0 || trail.steps.length === 0) {
      trail.show([librariesRoot(), step], true);
      return;
    }

    let base = trail.steps;
    if (replaced) {
      // The same entry, changed in place (a grid's sort or grouping): keep its title.
      const last = base.at(-1);
      if (last?.key === step.key) {
        trail.show([...base.slice(0, -1), { ...last, to: to.fullPath }], false);
        return;
      }
      base = base.slice(0, -1);
    }
    const index = base.findIndex((existing) => existing.key === step.key);
    trail.show(index >= 0 ? [...base.slice(0, index), { ...base[index], to: to.fullPath }] : [...base, step], false);
  });
}

// Pages whose trail doesn't depend on how you got there: the top pages, and Settings.
function fixedTrail(router, to) {
  const here = { key: to.path, to: to.fullPath, title: to.meta.title ?? '' };
  if (to.name === 'home') {
    return [{ ...here, title: 'Home' }];
  }
  if (to.name === 'libraries' || to.name === 'downloads' || to.name === 'not-found') {
    return [here];
  }
  if (to.name === 'library' && String(useLibrariesStore().only?.id) === to.params.libraryId) {
    return [{ ...here, title: useLibrariesStore().only.name }];
  }
  if (to.matched[0]?.path === '/settings') {
    // From 64rem Settings' tabs are beside the page, so its step isn't a link or a back
    // arrow's target there (wideLink false).
    const settings = { key: '/settings', to: '/settings', title: 'Settings', wideLink: false };
    if (to.name === 'settings') {
      return [settings];
    }
    const under = to.meta.back ? router.resolve({ name: to.meta.back }) : null;
    const tab = under ? [{ key: under.path, to: under.fullPath, title: under.meta.title ?? '' }] : [];
    return [settings, ...tab, here];
  }
  return null;
}

// Goes to a step of the trail: a real Back when it's the page just before this one, so
// history doesn't pile up; otherwise there, which cuts the trail back to it.
export function goToStep(router, step) {
  if (history.state?.back === step.to) {
    router.back();
  } else {
    router.push(step.to);
  }
}
