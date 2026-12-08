import { onBeforeUnmount, watch } from 'vue';

// Back closes an overlay (a dialog, side panel, bottom sheet, search) instead of changing the
// page hidden under it. Opening one adds a history entry for the same page, the page's state
// marked with how many are open ({ ...state, overlay: n }). Back to an entry of the same page
// closes the overlays above it, and the router never hears of it (that popstate stops here).
// Closing one any other way (×, Cancel, Escape, a tap outside) steps back over its entry, so
// history doesn't fill up. Going to another page closes them all and steps back first, so the
// next page's entry follows the page's own (Back from a search result goes to the page
// searched from). Entries left over from before a refresh are stepped over.

// The open overlays, in order: { close }.
const open = [];
let router = null;
// Our own step back, until its popstate arrives (or a moment passes, in case none does).
let stepping = 0;
const waiting = [];

const level = (state) => state?.overlay ?? 0;

function sync() {
  if (stepping) {
    return;
  }
  const at = level(history.state);
  if (open.length > at) {
    for (let n = at + 1; n <= open.length; n++) {
      history.pushState({ ...history.state, overlay: n }, '');
    }
  } else if (open.length < at) {
    stepping = setTimeout(stepped, 1000);
    history.go(open.length - at);
    return;
  }
  waiting.splice(0).forEach((resolve) => resolve());
}

function stepped() {
  clearTimeout(stepping);
  stepping = 0;
  sync();
}

// Registered before the router's own listener (this module loads first) and in the capture
// phase, so it hears every popstate first.
window.addEventListener(
  'popstate',
  (event) => {
    const page = router?.options.history.state?.position;
    if (page != null && event.state?.position !== page) {
      // Another page: the router's.
      return;
    }
    event.stopImmediatePropagation();
    if (stepping) {
      stepped();
      return;
    }
    const at = level(event.state);
    while (open.length > at) {
      open.pop().close();
    }
    sync();
  },
  true,
);

// Back closes this overlay while `model` (its open ref) is true.
export function useBackCloses(model) {
  const entry = { close: () => (model.value = false) };
  function remove() {
    const index = open.indexOf(entry);
    if (index >= 0) {
      open.splice(index, 1);
      sync();
    }
  }
  watch(
    model,
    (value) => {
      if (!value) {
        remove();
      } else if (!open.includes(entry)) {
        open.push(entry);
        sync();
      }
    },
    { immediate: true },
  );
  onBeforeUnmount(remove);
}

// Call once, with the router, before its other guards.
export function followOverlays(appRouter) {
  router = appRouter;
  let popped = false;
  router.options.history.listen(() => (popped = true));
  router.beforeEach(async () => {
    const pop = popped;
    popped = false;
    open.splice(0).reverse().forEach((entry) => entry.close());
    // Back / Forward have already left the page and its entries.
    if (!pop) {
      await new Promise((resolve) => {
        waiting.push(resolve);
        sync();
      });
    }
  });
}
