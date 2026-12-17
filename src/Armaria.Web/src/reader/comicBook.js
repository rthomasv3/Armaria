// Comics (CBZ files, and EPUBs in a Comics library): our own reader, the
// engine adapter, the same shape as reader/foliateBook.js and reader/pdfBook.js, so the
// reader screen is the same for every format. Pages come a page at a time through
// reader/bookFile.js' comicPage() as Blobs, at the width they're shown at (the server shrinks
// them to its next step).
//   fetching    the pages on screen first, alone: shrinking a page is the server's slowest
//               work, and pages asked for together share its processor, so the one being
//               waited for would come later. Once they're here (or 1.5 s have passed), the
//               next three spreads and the one before, nearest first and two pages at a
//               time, so the spread needed next is ready first and the server is left room
//               for its other work. A page turned to before its turn came is fetched at once
//   retries     a page on screen that the server couldn't be reached for is asked for again
//               until it arrives (reader/retries.js), and the reader hears (onWaiting) when
//               that has left the screen without a page for a while; a page the server
//               refuses or can't make stays marked as failed
//   positions   pages: resourceIndex is the page (0-based), progression always 0; two pages
//               side by side write the first in reading order, and a place opens the spread
//               holding it, so switching spreads or the shift never loses it
//   spreads     with Two pages side by side when the screen is wider than tall: the cover
//               alone, a wide page (a double page, or wider than tall) alone, the rest in
//               pairs; Shift by one stands page 2 alone too, pairing the rest one later
//   direction   right to left: a spread's first page on the right, turns slide the other way
//               (the reader swaps the tap zones, keys and swipes); setLayout's `direction`,
//               so the device's default can change while a comic that doesn't set one is open
//   fit         the whole page or spread fitted inside a small margin; zoom is relative to it,
//               1-4 in 5% steps: pinch, Ctrl / ⌘ + wheel and a double tap zoom around the
//               pointer, the settings' Zoom row and Ctrl / ⌘ + / − around the middle; never
//               saved. A turn keeps the zoom and starts at the top of the next page, at its
//               reading-order start (left, or right for right to left)
//   panning     zoomed in, a touch drag, the wheel or the middle mouse button moves around
//   Scrolling   (setLayout's `layout`: the device's comic layout, or forced by a comic marked
//               vertical, for webtoons): every page in one column with no gap, fitted to the
//               width up to 56rem; only the pages near the screen hold their pictures (the
//               rest are placeholders sized from the page list, so the scroll never jumps);
//               the position is the page at the top, reported once scrolling stops; zoom
//               widens the column around the pointer
//   no text     nothing to search, look up or time (the reading clock is told so)
import './comicBook.css';
import { comicPage } from './bookFile.js';
import { slideTurn } from './pageTurn.js';
import { createRetries, unreachable } from './retries.js';

const range = (from, to) => Array.from({ length: Math.round((to - from) / 0.05) + 1 }, (_, i) => Math.round((from + i * 0.05) * 100) / 100);
export const zoomSteps = range(1, 4);
// The server's widths (Services/ComicPageService.cs' SnapWidth); anything wider is the original.
const widthSteps = [320, 640, 960, 1280, 1600, 1920, 2560];
// Pages fetched ahead (spreads after the current one) and kept behind, and how many of
// them are on their way at a time.
const ahead = 3;
const behind = 1;
const aheadAtOnce = 2;
// How long a turn waits for its pages before showing them as they load, and how long the
// pages ahead wait for the ones on screen.
const turnWait = 1500;
// Scrolling: the column's widest (as PDF scrolling), and how far past the screen pages load.
const maxStripRem = 56;
const nearMargin = '200% 0px';

// The width to ask for to show a page `cssWidth` wide: the server's step at or above it, or
// null (the original) when that's no smaller than the page.
export function snapWidth(cssWidth, pageWidth) {
  const need = Math.ceil(cssWidth * (window.devicePixelRatio || 1));
  const step = widthSteps.find((s) => s >= need);
  return !step || !pageWidth || step >= pageWidth ? null : step;
}

// source: reader/bookFile.js' comicFile(). Callbacks as pdfBook's: onRelocate, onZoom,
// onWaiting. initial: { width, settings } (setLayout's, with `direction` resolved by the
// reader), applied before the first page shows.
export async function openComicBook(container, source, { onRelocate, onZoom, onWaiting, initial }) {
  const { bookId, fileId, pages } = source;
  const count = pages.length;
  if (!count) {
    throw new Error('This comic has no pages.');
  }
  let rtl = false;

  const scroller = document.createElement('div');
  scroller.className = 'comic-book';
  scroller.tabIndex = -1;
  const spreadEl = document.createElement('div');
  spreadEl.className = 'comic-spread';
  scroller.append(spreadEl);
  container.append(scroller);

  let restoring = false;
  let animated = true;
  // The Scrolling layout (a column of every page) rather than Pages.
  let scrolling = false;
  let twoUp = false;
  let shift = false;
  let margin = 0;
  let marginBottom = 0;
  let zoom = 1;
  // Each spread: the page indexes in it, in reading order.
  let spreads = [];
  let at = -1;
  let last = null;
  // Destroyed: pages still arriving are let go.
  let closed = false;

  const wide = (index) => pages[index].doublePage || pages[index].width > pages[index].height;
  const aspect = (index) => (pages[index].width && pages[index].height ? pages[index].width / pages[index].height : 2 / 3);

  function buildSpreads() {
    if (!twoUp) {
      return pages.map((_, index) => [index]);
    }
    const out = [[0]];
    let index = 1;
    if (shift && index < count) {
      out.push([index++]);
    }
    while (index < count) {
      if (!wide(index) && index + 1 < count && !wide(index + 1)) {
        out.push([index, index + 1]);
        index += 2;
      } else {
        out.push([index++]);
      }
    }
    return out;
  }

  const spreadOf = (index) => Math.max(0, spreads.findIndex((spread) => spread.includes(index)));

  // Pages ---------------------------------------------------------------------------

  // Fetched pages: index -> { width (asked for; null the original), url }, the copy shown;
  // and the copies on their way, sharper ones replacing what's shown as they arrive. Only the
  // spreads near the current one are kept; the rest are let go.
  const loaded = new Map();
  const pending = new Map();
  // A copy fetched at `have` serves a page wanted at `want` (null: the original).
  const enough = (have, want) => have === null || (want !== null && have >= want);

  // The page at (at least) `width`: { width, ready (a promise of its url) }.
  function load(index, width) {
    const shown = loaded.get(index);
    if (shown && enough(shown.width, width)) {
      return { width: shown.width, ready: Promise.resolve(shown.url) };
    }
    const coming = pending.get(index);
    if (coming && enough(coming.width, width)) {
      return coming;
    }
    const entry = { width, ready: null };
    entry.ready = comicPage(bookId, fileId, index, width).then(
      (blob) => {
        if (pending.get(index) === entry) {
          pending.delete(index);
        }
        failingSince = 0;
        const now = loaded.get(index);
        // Closed, or scrolled far away while it came: let go.
        if (closed || (scrolling && !near.has(index))) {
          return null;
        }
        // A sharper copy got here first: it stays.
        if (now && enough(now.width, width)) {
          return now.url;
        }
        const url = URL.createObjectURL(blob);
        loaded.set(index, { width, url });
        if (now) {
          URL.revokeObjectURL(now.url);
        }
        return url;
      },
      (error) => {
        if (pending.get(index) === entry) {
          pending.delete(index);
        }
        throw error;
      },
    );
    pending.set(index, entry);
    return entry;
  }

  function keepNear(center) {
    const keep = new Set();
    for (let s = Math.max(0, center - behind - 1); s <= Math.min(spreads.length - 1, center + ahead + 1); s++) {
      spreads[s].forEach((index) => keep.add(index));
    }
    for (const [index, entry] of loaded) {
      if (!keep.has(index)) {
        URL.revokeObjectURL(entry.url);
        loaded.delete(index);
      }
    }
  }

  // Pages on screen the server couldn't be reached for, asked for again until they arrive.
  //   retrying       index -> the image waiting for it
  //   failingSince   when the first page asked for since anything last arrived was asked
  //                  for: a page that fails after it has been awaited since then, so the
  //                  reader isn't told again, a few seconds late, after every turn
  const retrying = new Map();
  let failingSince = 0;
  let waiting = false;
  // Still where it would be seen (Scrolling: near the screen).
  const wanted = (img) => img.isConnected && (!scrolling || near.has(Number(img.dataset.index)));
  const retries = createRetries((index) => {
    const img = retrying.get(index);
    if (!closed && img && wanted(img)) {
      fill([img]);
    } else {
      forget(index);
      tellWaiting();
    }
  }, tellWaiting);
  function forget(index) {
    retrying.delete(index);
    retries.drop(index);
  }
  // Scrolling: the images on screen.
  function onScreen() {
    const box = scroller.getBoundingClientRect();
    return [...near]
      .map((index) => spreadEl.children[index])
      .filter((img) => {
        const rect = img?.getBoundingClientRect();
        return rect && rect.bottom > box.top && rect.top < box.bottom;
      });
  }
  // Waiting: a page on screen has no picture at all and has been asked for long enough.
  // Scrolling, only while nothing on screen has one (a page among others shows as failed).
  function tellWaiting() {
    const blank = (img) => img && wanted(img) && !img.getAttribute('src');
    const late = retries.late().map((index) => retrying.get(index)).filter(blank);
    let next = late.length > 0;
    if (next && scrolling) {
      const shown = onScreen();
      next = late.some((img) => shown.includes(img)) && !shown.some((img) => img.getAttribute('src'));
    }
    if (next !== waiting) {
      waiting = next;
      onWaiting?.(waiting);
    }
  }

  // The pages wanted beyond the ones on screen, nearest first: [{ index, width }]. Filled
  // again from the new place on every move, so pages no longer near are never asked for.
  let queue = [];
  let fetchingAhead = 0;
  function fetchAhead() {
    while (!closed && fetchingAhead < aheadAtOnce && queue.length) {
      const { index, width } = queue.shift();
      // Not when it's here already, or on its way (it may be on screen by now).
      const have = [loaded.get(index), pending.get(index)].some((entry) => entry && enough(entry.width, width));
      if (!have) {
        fetchingAhead++;
        load(index, width)
          .ready.catch(() => {})
          .finally(() => {
            fetchingAhead--;
            fetchAhead();
          });
      }
    }
  }

  // Layout and fit --------------------------------------------------------------------

  // The fitted height of a spread's pages (equal heights, side by side), in CSS px.
  function fitHeight(spread) {
    const width = scroller.clientWidth - 2 * margin;
    const height = scroller.clientHeight - margin - marginBottom;
    const across = spread.reduce((sum, index) => sum + aspect(index), 0);
    return Math.max(1, Math.min(height, width / across));
  }

  // Scrolling: the column's width at the current zoom.
  function stripWidth() {
    const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
    return Math.min(scroller.clientWidth, maxStripRem * rem) * zoom;
  }

  // Scrolling: every page as an image, sized from the page list; the observer gives the ones
  // near the screen their pictures and takes them from the rest.
  const near = new Set();
  const observer = new IntersectionObserver(
    (entries) => {
      for (const entry of entries) {
        const img = entry.target;
        const index = Number(img.dataset.index);
        if (entry.isIntersecting) {
          near.add(index);
          fill([img]);
        } else {
          near.delete(index);
          img.removeAttribute('src');
          const shown = loaded.get(index);
          if (shown) {
            URL.revokeObjectURL(shown.url);
            loaded.delete(index);
          }
        }
      }
    },
    { root: scroller, rootMargin: nearMargin },
  );

  function drawStrip() {
    const width = stripWidth();
    const images = pages.map((_, index) => {
      const img = document.createElement('img');
      img.alt = `Page ${index + 1}`;
      img.draggable = false;
      img.dataset.index = String(index);
      size(img, index, width / aspect(index));
      return img;
    });
    spreadEl.replaceChildren(...images);
    images.forEach((img) => observer.observe(img));
  }

  function sizeStrip() {
    const width = stripWidth();
    for (const img of spreadEl.children) {
      size(img, Number(img.dataset.index), width / aspect(Number(img.dataset.index)));
    }
  }

  // Lets go of every picture (switching layouts).
  function releaseAll() {
    observer.disconnect();
    near.clear();
    for (const entry of loaded.values()) {
      URL.revokeObjectURL(entry.url);
    }
    loaded.clear();
    queue = [];
    [...retrying.keys()].forEach(forget);
    tellWaiting();
  }

  // Scrolling: the page at the top of the screen (the first whose bottom is below it), and
  // how far down it the top is (0-1).
  function topOf() {
    const top = scroller.getBoundingClientRect().top + 1;
    const images = spreadEl.children;
    let lo = 0;
    let hi = images.length - 1;
    while (lo < hi) {
      const mid = (lo + hi) >> 1;
      if (images[mid].getBoundingClientRect().bottom <= top) {
        lo = mid + 1;
      } else {
        hi = mid;
      }
    }
    const rect = images[lo]?.getBoundingClientRect();
    return { index: lo, fraction: rect?.height ? Math.min(1, Math.max(0, (top - rect.top) / rect.height)) : 0 };
  }

  // Scrolling: the top of page `index` (plus `fraction` of it) at the top of the screen.
  function scrollToPage(index, fraction = 0) {
    const img = spreadEl.children[index];
    if (!img) {
      return;
    }
    const rect = img.getBoundingClientRect();
    scroller.scrollTop += rect.top + fraction * rect.height - scroller.getBoundingClientRect().top;
  }

  // Scrolling: the place is reported once scrolling has stopped a moment.
  let scrollTimer = 0;
  function onScroll() {
    if (!scrolling) {
      return;
    }
    clearTimeout(scrollTimer);
    scrollTimer = setTimeout(() => {
      if (scrolling) {
        relocateAt(topOf().index);
        tellWaiting();
      }
    }, 150);
  }
  scroller.addEventListener('scroll', onScroll, { passive: true });

  // The images for spread `s` at the current zoom, their sources asked for at that size.
  function draw(s) {
    const spread = spreads[s];
    const height = fitHeight(spread) * zoom;
    const images = spread.map((index) => {
      const img = document.createElement('img');
      img.alt = `Page ${index + 1}`;
      img.draggable = false;
      img.dataset.index = String(index);
      size(img, index, height);
      return img;
    });
    spreadEl.replaceChildren(...images);
    return images;
  }

  function size(img, index, height) {
    const width = Math.round(height * aspect(index));
    img.style.width = `${width}px`;
    img.style.height = `${Math.round(height)}px`;
  }

  // Gives each image its page at its current size: at once when it's here, else as it comes.
  // Resolves when every one has its source (or failed).
  function fill(images) {
    return Promise.all(
      images.map(async (img) => {
        const index = Number(img.dataset.index);
        const asked = Date.now();
        const entry = load(index, snapWidth(img.offsetWidth || parseFloat(img.style.width), pages[index].width));
        const shown = loaded.get(index);
        if (shown?.url && img.src !== shown.url) {
          img.src = shown.url;
        }
        try {
          const url = await entry.ready;
          if (img.isConnected && loaded.get(index)?.url === url && img.src !== url) {
            img.src = url;
            await img.decode().catch(() => {});
          }
          img.classList.remove('failed');
          retrying.delete(index);
          // Back after failing: the pages around it are asked for again too.
          if (retries.arrived(index) && !scrolling && !closed) {
            prefetch();
          }
        } catch (error) {
          img.classList.add('failed');
          if (!closed && unreachable(error) && wanted(img)) {
            failingSince ||= asked;
            retrying.set(index, img);
            retries.failed(index, Math.min(asked, failingSince));
          }
        }
      }),
    );
  }

  // Queues the spreads around the current one: the ones ahead in reading order, then the
  // one before (already here when reading forwards).
  function prefetch() {
    const around = [];
    for (let s = at + 1; s <= Math.min(spreads.length - 1, at + ahead); s++) {
      around.push(s);
    }
    if (at > 0) {
      around.push(at - 1);
    }
    queue = around.flatMap((s) => {
      const height = fitHeight(spreads[s]) * zoom;
      return spreads[s].map((index) => ({ index, width: snapWidth(height * aspect(index), pages[index].width) }));
    });
    keepNear(at);
    fetchAhead();
  }

  // Shows spread `s` (no turn of its own); resolves once its pages are drawn, or after
  // `wait` ms with whatever has come. The pages around it are asked for only once its own
  // are here (or `turnWait` has passed), unless the reader has moved on by then.
  let shows = 0;
  async function show(s, { wait = 0 } = {}) {
    at = s;
    const mine = ++shows;
    const images = draw(s);
    startAtTop();
    const filled = fill(images);
    // The pages left behind are no longer waited for; these may be, by now.
    filled.then(tellWaiting);
    const after = (ms) => Promise.race([filled, new Promise((resolve) => setTimeout(resolve, ms))]);
    after(turnWait).then(() => {
      if (mine === shows && !closed && !scrolling) {
        prefetch();
      }
    });
    if (wait) {
      await after(wait);
    }
    relocate();
  }

  // The top of the page, at its reading-order start.
  function startAtTop() {
    scroller.scrollTop = 0;
    scroller.scrollLeft = rtl ? scroller.scrollWidth : 0;
  }

  // settings: { layout ('pages' | 'scroll', in effect), direction, spreads, comicShift,
  // animated }. Returns { sideRem } (the quiet status's inset).
  function applyLayout(width, settings) {
    const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
    animated = settings.animated;
    rtl = settings.direction === 'rtl';
    spreadEl.dataset.dir = rtl ? 'rtl' : 'ltr';
    const wasScrolling = scrolling;
    scrolling = settings.layout === 'scroll';
    spreadEl.dataset.layout = scrolling ? 'scroll' : 'pages';
    const before = twoUp;
    const shiftBefore = shift;
    twoUp = !scrolling && Boolean(settings.spreads) && scroller.offsetWidth > scroller.offsetHeight;
    shift = Boolean(settings.comicShift);
    // Pages: a small margin all round; the status sits below this area (BookReader's status
    // room), so the bottom margin is what it doesn't already take. Scrolling: none.
    margin = scrolling ? 0 : Math.round(0.5 * rem);
    const below = container.getBoundingClientRect().bottom - scroller.getBoundingClientRect().bottom;
    marginBottom = scrolling ? 0 : Math.max(margin, Math.round(margin - below));
    scroller.style.setProperty('--comic-margin', `${margin}px`);
    scroller.style.setProperty('--comic-margin-bottom', `${marginBottom}px`);
    if (wasScrolling !== scrolling) {
      // A new layout opens fitted, on the same page.
      zoom = 1;
      onZoom?.(zoom);
      releaseAll();
      spreads = buildSpreads();
      if (scrolling) {
        drawStrip();
        if (at >= 0) {
          showPage(last ?? 0);
        }
      } else if (at >= 0) {
        show(spreadOf(last ?? 0));
      }
    } else if (scrolling) {
      if (at >= 0) {
        resize();
      }
    } else if (!spreads.length || before !== twoUp || shiftBefore !== shift) {
      const page = last ?? 0;
      spreads = buildSpreads();
      if (at >= 0) {
        show(spreadOf(page));
      }
    } else if (at >= 0) {
      resize();
    }
    return { sideRem: width >= 48 * rem ? 2 : 1.375 };
  }

  // The window changed size: the same spread fitted again (Scrolling: the column, keeping the
  // place at the top), sharper pages if it grew.
  function resize() {
    if (scrolling) {
      const { index, fraction } = topOf();
      sizeStrip();
      scrollToPage(index, fraction);
      fill([...near].map((i) => spreadEl.children[i]));
      return;
    }
    const height = fitHeight(spreads[at]) * zoom;
    for (const img of spreadEl.children) {
      size(img, Number(img.dataset.index), height);
    }
    fill([...spreadEl.children]);
  }

  // Moves -----------------------------------------------------------------------------

  function relocate() {
    if (scrolling) {
      relocateAt(at);
      return;
    }
    const first = spreads[at][0];
    const before = last;
    last = first;
    const shown = spreads[at];
    onRelocate({
      position: position(),
      reading: !restoring && before !== last,
      chapter: null,
      fraction: (first + 1) / count,
      place: { index: first, fraction: 0 },
      tocId: null,
      page: shown.length > 1 ? `${shown[0] + 1}–${shown[shown.length - 1] + 1}` : String(first + 1),
    });
  }

  // Scrolling: page `index` is at the top.
  function relocateAt(index) {
    at = index;
    const before = last;
    last = index;
    onRelocate({
      position: position(),
      reading: !restoring && before !== last,
      chapter: null,
      fraction: (index + 1) / count,
      place: { index, fraction: 0 },
      tocId: null,
      page: String(index + 1),
    });
  }

  // Scrolling: page `index` at the top of the screen, at once.
  function showPage(index) {
    scrollToPage(index);
    relocateAt(index);
  }

  function position() {
    return last === null ? null : { resourceIndex: last, progression: 0, anchorKind: 'none', anchor: null };
  }

  async function quietly(move) {
    restoring = true;
    try {
      await move();
    } finally {
      restoring = false;
    }
  }

  // A jump (restore, the scrubber, a bookmark, Back): straight there.
  function goToIndex(index) {
    const target = Math.min(count - 1, Math.max(0, index));
    if (scrolling) {
      showPage(target);
      return Promise.resolve();
    }
    return show(spreadOf(target));
  }

  async function turn(dir) {
    // Scrolling: the turn keys move a screen.
    if (scrolling) {
      scroller.scrollBy({ top: dir * scroller.clientHeight * 0.9, behavior: animated ? 'smooth' : 'auto' });
      return;
    }
    const target = at + dir;
    if (target < 0 || target >= spreads.length) {
      return;
    }
    const forward = dir > 0;
    scroller.classList.add('turning');
    try {
      await slideTurn({
        // The page leaves the way the reader reads: left in a left-to-right comic, right in
        // a right-to-left one (and back the other way).
        slide: forward !== rtl ? 'left' : 'right',
        animated,
        clip: 'inset(0)',
        shift: scroller.clientWidth,
        move: () => show(target, { wait: turnWait }),
      });
    } finally {
      scroller.classList.remove('turning');
    }
  }

  // Zoom ------------------------------------------------------------------------------

  let sharpenTimer = 0;

  // Zooms keeping one point where it is: the pointer's (`origin`, client coordinates), else
  // the middle of the screen. The images stretch at once and are asked for sharper once the
  // zoom has rested a moment.
  function setZoom(value, origin) {
    const next = Math.min(4, Math.max(1, value));
    if (Math.abs(next - zoom) < 0.0005 || at < 0) {
      return;
    }
    if (scrolling) {
      zoomStrip(next, origin);
      return;
    }
    const box = scroller.getBoundingClientRect();
    const point = origin ?? [box.left + box.width / 2, box.top + box.height / 2];
    const before = spreadEl.getBoundingClientRect();
    const fx = before.width ? (point[0] - before.left) / before.width : 0.5;
    const fy = before.height ? (point[1] - before.top) / before.height : 0.5;
    zoom = next;
    const height = fitHeight(spreads[at]) * zoom;
    for (const img of spreadEl.children) {
      size(img, Number(img.dataset.index), height);
    }
    const after = spreadEl.getBoundingClientRect();
    scroller.scrollLeft += after.left + fx * after.width - point[0];
    scroller.scrollTop += after.top + fy * after.height - point[1];
    clearTimeout(sharpenTimer);
    sharpenTimer = setTimeout(() => fill([...spreadEl.children]), 300);
    onZoom?.(zoom);
  }

  // Scrolling: the whole column widens or narrows around the point; the pages near the
  // screen are asked for sharper once it rests.
  function zoomStrip(next, origin) {
    const box = scroller.getBoundingClientRect();
    const point = origin ?? [box.left + box.width / 2, box.top + box.height / 2];
    const before = spreadEl.getBoundingClientRect();
    const fx = before.width ? (point[0] - before.left) / before.width : 0.5;
    const fy = before.height ? (point[1] - before.top) / before.height : 0;
    zoom = next;
    sizeStrip();
    const after = spreadEl.getBoundingClientRect();
    scroller.scrollLeft += after.left + fx * after.width - point[0];
    scroller.scrollTop += after.top + fy * after.height - point[1];
    clearTimeout(sharpenTimer);
    sharpenTimer = setTimeout(() => fill([...near].map((i) => spreadEl.children[i])), 300);
    onZoom?.(zoom);
  }

  // Pinch (two fingers) zooms around their middle.
  let pinch = null;
  const distance = (touches) => Math.hypot(touches[0].clientX - touches[1].clientX, touches[0].clientY - touches[1].clientY);
  const middle = (touches) => [(touches[0].clientX + touches[1].clientX) / 2, (touches[0].clientY + touches[1].clientY) / 2];
  function onTouchStart(event) {
    if (event.touches.length === 2) {
      pinch = { distance: distance(event.touches), zoom };
    }
  }
  function onTouchMove(event) {
    if (!pinch || event.touches.length !== 2) {
      return;
    }
    event.preventDefault();
    setZoom(pinch.zoom * (distance(event.touches) / pinch.distance), middle(event.touches));
  }
  function onTouchEnd(event) {
    if (event.touches.length < 2) {
      pinch = null;
    }
  }
  // Ctrl / ⌘ + wheel (and a trackpad's pinch) zooms at the pointer instead of the whole app.
  function onWheel(event) {
    if (!event.ctrlKey && !event.metaKey) {
      return;
    }
    event.preventDefault();
    const delta = event.deltaMode === 1 ? event.deltaY * 16 : event.deltaY;
    setZoom(zoom * Math.exp(-delta / 300), [event.clientX, event.clientY]);
  }

  // The middle mouse button drags the page around (instead of the browser's autoscroll).
  let pan = null;
  function onMouseDown(event) {
    if (event.button !== 1) {
      return;
    }
    event.preventDefault();
    pan = { x: event.clientX, y: event.clientY, left: scroller.scrollLeft, top: scroller.scrollTop };
    scroller.classList.add('panning');
    window.addEventListener('mousemove', onPanMove);
    window.addEventListener('mouseup', onPanEnd);
  }
  function onPanMove(event) {
    scroller.scrollLeft = pan.left - (event.clientX - pan.x);
    scroller.scrollTop = pan.top - (event.clientY - pan.y);
  }
  function onPanEnd(event) {
    if (event.button === 1) {
      endPan();
    }
  }
  function endPan() {
    pan = null;
    scroller.classList.remove('panning');
    window.removeEventListener('mousemove', onPanMove);
    window.removeEventListener('mouseup', onPanEnd);
  }
  scroller.addEventListener('touchstart', onTouchStart, { passive: true });
  scroller.addEventListener('touchmove', onTouchMove, { passive: false });
  scroller.addEventListener('touchend', onTouchEnd, { passive: true });
  scroller.addEventListener('wheel', onWheel, { passive: false });
  scroller.addEventListener('mousedown', onMouseDown);

  if (initial) {
    applyLayout(initial.width, initial.settings);
  }

  // Bookmarks: a page; in view when it's on screen (either page of a spread); listed as
  // "Page 12" (no text, so no snippet).
  function bookmarksInView(list) {
    const shown = at < 0 ? [] : scrolling ? pagesOnScreen() : spreads[at];
    return list.filter((bookmark) => shown.includes(bookmark.resourceIndex)).map((bookmark) => bookmark.id);
  }

  // Scrolling: the pages with any part on screen.
  function pagesOnScreen() {
    const box = scroller.getBoundingClientRect();
    const found = [];
    for (let index = topOf().index; index < count; index++) {
      const rect = spreadEl.children[index].getBoundingClientRect();
      if (rect.top >= box.bottom) {
        break;
      }
      found.push(index);
    }
    return found;
  }

  async function describeBookmarks(list) {
    return new Map(list.map((bookmark) => [bookmark.id, { heading: null, headingId: null, page: String(bookmark.resourceIndex + 1) }]));
  }

  // The page at a fraction of the comic (the scrubber): page n covers up to n / count.
  function placeAt(total) {
    const fraction = Math.min(1, Math.max(0, total));
    return { index: Math.min(count - 1, Math.max(0, Math.ceil(fraction * count) - 1)), fraction: 0 };
  }

  const labels = pages.map((_, index) => ({ label: String(index + 1), index }));

  return {
    get dir() {
      return rtl ? 'rtl' : 'ltr';
    },
    // Two pages side by side now (the settings show Shift by one only then).
    get twoUp() {
      return twoUp;
    },
    // Scrolling now (the settings' layout, or a comic marked vertical).
    get scrolling() {
      return scrolling;
    },
    // Every page weighs the same (the server's formula: pages up to and including this one).
    sizes: new Array(count).fill(1),
    contents: [],
    pages: labels,
    lastPage: String(count),
    sectionStarts: pages.map((_, index) => (index + 1) / count),
    position,
    get atEnd() {
      return scrolling ? scroller.scrollTop + scroller.clientHeight >= scroller.scrollHeight - 2 : at >= spreads.length - 1;
    },
    // Scrolling: the top and the bottom of the whole comic (the reader's pull past the end).
    get atSectionStart() {
      return scrolling ? scroller.scrollTop <= 1 : at <= 0;
    },
    get atSectionEnd() {
      return scrolling ? scroller.scrollTop + scroller.clientHeight >= scroller.scrollHeight - 2 : at >= spreads.length - 1;
    },
    start: () => quietly(() => goToIndex(0)),
    restore: (saved) => quietly(() => goToIndex(saved.resourceIndex)),
    next: () => turn(1),
    prev: () => turn(-1),
    goToFraction: (total) => goToIndex(placeAt(total).index),
    goToPosition: (saved) => goToIndex(saved.resourceIndex),
    bookmarkHere: async () => (position() ? { ...position(), snippet: null } : null),
    bookmarksInView,
    describeBookmarks,
    placeAt,
    pageAt: (total) => String(placeAt(total).index + 1),
    entryAt: () => null,
    pageOfEntry: () => null,
    // A page's picture for the scrubber (a Blob, at a thumbnail's width) and its size.
    thumbnail: (index, width) => comicPage(bookId, fileId, index, snapWidth(width, pages[index].width)),
    pageSize: (index) => pages[index],
    // The reader handles swipes (turns when not zoomed in).
    swipes: false,
    // Nothing to search, look up or time.
    textless: true,
    // Zoomed in on a page (Scrolling always moves by scrolling, so it never counts).
    get zoomed() {
      return !scrolling && zoom > 1.001;
    },
    zoom: {
      get value() {
        return zoom;
      },
      steps: zoomSteps,
      set: (value) => setZoom(value),
      step(dir) {
        const next = dir > 0 ? zoomSteps.find((s) => s > zoom + 0.001) : [...zoomSteps].reverse().find((s) => s < zoom - 0.001);
        if (next !== undefined) {
          setZoom(next);
        }
      },
      reset: () => setZoom(1),
      // A double tap or click: 2× at that spot, again back to fit.
      toggle: (origin) => setZoom(zoom > 1.001 ? 1 : 2, zoom > 1.001 ? null : origin),
    },
    setLook: () => {},
    setLayout: applyLayout,
    focus: () => scroller.focus({ preventScroll: true }),
    destroy() {
      clearTimeout(sharpenTimer);
      clearTimeout(scrollTimer);
      observer.disconnect();
      scroller.removeEventListener('scroll', onScroll);
      scroller.removeEventListener('wheel', onWheel);
      scroller.removeEventListener('touchstart', onTouchStart);
      scroller.removeEventListener('touchmove', onTouchMove);
      scroller.removeEventListener('touchend', onTouchEnd);
      scroller.removeEventListener('mousedown', onMouseDown);
      endPan();
      for (const entry of loaded.values()) {
        URL.revokeObjectURL(entry.url);
      }
      loaded.clear();
      pending.clear();
      queue = [];
      retries.stop();
      closed = true;
      scroller.remove();
    },
  };
}
