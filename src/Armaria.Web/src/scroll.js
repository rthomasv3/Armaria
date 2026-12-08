// Scrolling and restoring it on Back/Forward.
//
// The app shell's content area under the header is what scrolls (so its scrollbar
// starts under the header). AppShell registers it; pages outside the shell (sign-in)
// scroll the window, and scroller() says which one is live.
//
// The router's own restore only knows the window, so positions are kept here, per
// history entry. A page whose height depends on data (the virtual book grid) isn't tall
// enough yet when the router would scroll, so routes with meta.waitForContent hold the
// restore until the page calls contentReady(), or a few seconds pass.

let container = null;
const saved = new Map();
let currentEntry = null;

export function setScrollContainer(element) {
  container = element;
}

// The element that scrolls the page content, or null when it's the window.
export function scroller() {
  return container && getComputedStyle(container).overflowY !== 'visible' ? container : null;
}

function scrollTop() {
  const element = scroller();
  return element ? element.scrollTop : window.scrollY;
}

export function scrollToTop(top) {
  const element = scroller();
  if (element) {
    element.scrollTop = top;
  } else {
    window.scrollTo(0, top);
  }
}

// vue-router numbers history entries (history.state.position).
function entryKey() {
  return history.state?.position ?? null;
}

// Before leaving an entry (called from beforeEach; on Back the browser has already
// switched history.state, so the entry being left is the one recorded by afterEach).
export function rememberScroll() {
  if (currentEntry !== null) {
    saved.set(currentEntry, scrollTop());
  }
}

export function enteredEntry() {
  currentEntry = entryKey();
}

export function savedScroll() {
  return saved.get(entryKey()) ?? 0;
}

let ready = false;
let release = null;

export function resetContentReady() {
  ready = false;
  release = null;
}

export function contentReady() {
  ready = true;
  release?.();
  release = null;
}

export function whenContentReady() {
  return ready
    ? Promise.resolve()
    : new Promise((resolve) => {
        release = resolve;
        setTimeout(resolve, 3000);
      });
}
