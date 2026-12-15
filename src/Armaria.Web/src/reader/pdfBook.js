// PDFs through pdf.js's viewer layer: the engine adapter,
// the same shape as reader/foliateBook.js, so the reader screen is the same for both.
// pdf.js's `PDFViewer` lays the pages out (mixed sizes, one page at a time or a scrolling
// column that renders only the pages near the screen, odd / even spreads), keeps them sharp
// (each canvas pixel one device pixel) and adds the text layer and links; every control
// around it is the reader's.
//   positions    pages: resourceIndex is the page (0-based), progression always 0
//   Pages        one page (or spread) at a time, each page fitted whole inside the margins;
//                turns slide like a book's (reader/pageTurn.js)
//   Scrolling    a column of pages fitted to the width, up to 56rem, keeping their relative
//                sizes
//   zoom         relative to the fit (1 = Fit): Pages 1-4, Scrolling 0.5-4; pinch, Ctrl / ⌘ +
//                wheel and a double tap or click zoom around the pointer; the settings' Zoom
//                row and Ctrl / ⌘ + / − step 5% around the middle of the screen; never saved
//   panning      zoomed in (or scrolling), dragging with the middle mouse button moves the
//                page; touch drags it, a wheel or trackpad scrolls it
//   the look     the page canvases get a filter for the reading theme (reader/pdfBook.css)
//   search       pdf.js's find controller matches (ligatures, hyphens at line ends, quotes,
//                accents) and tints the matches in the text layer; the results list is read
//                from it page by page (see search() below)
import { AnnotationEditorType, AnnotationMode, getDocument, GlobalWorkerOptions, PDFDataRangeTransport } from 'pdfjs-dist/legacy/build/pdf.mjs';
import workerUrl from 'pdfjs-dist/legacy/build/pdf.worker.min.mjs?url';
import { EventBus, LinkTarget, PDFFindController, PDFLinkService, PDFViewer, RenderingStates, ScrollMode, SpreadMode } from 'pdfjs-dist/legacy/web/pdf_viewer.mjs';
import 'pdfjs-dist/legacy/web/pdf_viewer.css';
import './pdfBook.css';
import { snippetOf } from './bookmarks.js';
import { slideTurn } from './pageTurn.js';

GlobalWorkerOptions.workerSrc = workerUrl;

// Served by the web app (vite.config.js copies them into /pdfjs/).
const pdfjsData = { cMapUrl: '/pdfjs/cmaps/', cMapPacked: true, standardFontDataUrl: '/pdfjs/standard_fonts/', wasmUrl: '/pdfjs/wasm/' };

// Zoom steps for the settings' row and Ctrl + / − (relative to the fit): every 5%.
const range = (from, to) => Array.from({ length: Math.round((to - from) / 0.05) + 1 }, (_, i) => Math.round((from + i * 0.05) * 100) / 100);
export const zoomSteps = { pages: range(1, 4), scroll: range(0.5, 4) };
const maxWidthRem = 56;
// How bright pages as printed show in a dark theme (Dark pages off).
const dimmed = 0.82;

// A CSS color as [r, g, b], each 0-1 (the paper filter needs plain numbers).
function rgbOf(color) {
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 1;
  const context = canvas.getContext('2d');
  context.fillStyle = color;
  context.fillRect(0, 0, 1, 1);
  const [r, g, b] = context.getImageData(0, 0, 1, 1).data;
  return [r / 255, g / 255, b / 255].map((n) => n.toFixed(4));
}

// A PDF page with fewer characters of text than this is a scanned page.
const minTextPerPage = 40;

// A part of the file that didn't arrive is asked for again after these waits (ms), the last
// one from then on, and the reader hears (onWaiting) once a part that failed has been
// awaited this long.
const retryWaits = [1000, 2000, 4000, 8000];
const waitingAfter = 3000;
// The server's answer means the file isn't there for this user any more, which asking again
// won't change. A 401 is the session ending: the app signs out on its own.
const refused = (error) => error.status >= 400 && error.status < 500 && ![401, 408, 429].includes(error.status);

// source: reader/bookFile.js' pdfFile() result. Callbacks as foliateBook's, plus
// onZoom(zoom) whenever the zoom changes (the settings' row shows it). initial: { look
// (setLook's), width, settings (setLayout's) }, applied before pdf.js draws anything, and
// the page area stays hidden until start() or restore() has put it on its page, so opening
// never shows page 1 at pdf.js's own size and look first. A PDF read from the server a part
// at a time (see "parts" below) also takes onWaiting(waiting): true while the opening, or
// the page on screen, has been held up for a while by a part that won't arrive; onGone(error)
// when the server says the file isn't there any more; and signal, aborted when the reader
// closes before this has opened.
export async function openPdfBook(container, source, { onRelocate, onText, onLink, onZoom, onWaiting, onGone, signal, initial }) {
  const scroller = document.createElement('div');
  scroller.className = 'pdf-book';
  scroller.tabIndex = -1;
  const pagesEl = document.createElement('div');
  pagesEl.className = 'pdfViewer';
  scroller.append(pagesEl);
  container.append(scroller);

  // Sepia's paper color as a filter on the drawn page (pdfBook.css): white becomes the paper,
  // black stays black, colors keep their hue. A filter touches only what's drawn, so a page
  // still loading shows the plain background (a blended layer turned it a darker tan).
  const svgNS = 'http://www.w3.org/2000/svg';
  const paper = document.createElementNS(svgNS, 'svg');
  paper.setAttribute('aria-hidden', 'true');
  paper.style.cssText = 'position: absolute; width: 0; height: 0;';
  const paperFilter = document.createElementNS(svgNS, 'filter');
  paperFilter.id = 'pdf-book-paper';
  paperFilter.setAttribute('color-interpolation-filters', 'sRGB');
  const paperMatrix = document.createElementNS(svgNS, 'feColorMatrix');
  paperMatrix.setAttribute('type', 'matrix');
  paperFilter.append(paperMatrix);
  paper.append(paperFilter);
  scroller.append(paper);
  scroller.style.visibility = 'hidden';
  const reveal = () => scroller.style.removeProperty('visibility');

  // The state the event handlers below share (pages can render while the outline loads).
  let restoring = false;
  let last = null;
  let scrolled = false;
  let spreads = false;
  let animated = true;
  // Pages: the space above and below the page (the status, below the area, takes part of
  // the bottom margin), in px.
  let marginTop = 0;
  let marginBottom = 0;
  let sideMargin = 0;
  let zoom = 1;
  let fit = 1;
  // A fit in progress: the page changes it causes aren't moves.
  let fitting = false;
  let contents = [];

  // Parts: pdf.js asks for the file a part at a time, as pages need them, and can't be told
  // that one failed: it waits for the part for good, and so does every page that needs it.
  // So a part that fails is asked for again until it arrives, after a growing wait and at
  // once when the browser says the connection is back; pdf.js draws the page when it does.
  //   held        the parts that have failed and not arrived yet, by where they begin
  //   pageDrawn   whether the page on screen is all drawn (never while opening)
  let transport = null;
  let stopped = false;
  let waiting = false;
  let pageDrawn = () => false;
  const held = new Map();
  function tellWaiting() {
    const now = Date.now();
    const late = [...held.values()].some((part) => now - part.since >= waitingAfter);
    const next = late && !pageDrawn();
    if (next !== waiting) {
      waiting = next;
      scroller.classList.toggle('waiting', waiting);
      onWaiting?.(waiting);
    }
  }
  function readPart(begin, end, asked = Date.now()) {
    source.readRange(begin, end).then(
      (bytes) => {
        if (stopped) {
          return;
        }
        clearTimeout(held.get(begin)?.lateTimer);
        held.delete(begin);
        transport.onDataRange(begin, bytes);
        tellWaiting();
      },
      (error) => {
        if (stopped) {
          return;
        }
        if (refused(error)) {
          stopParts();
          onGone?.(error);
          return;
        }
        // Counted from when it was first asked for: a server that never answered has
        // already kept the page waiting for the whole time limit.
        let part = held.get(begin);
        if (!part) {
          part = { begin, end, tries: 0, since: asked, timer: 0, lateTimer: setTimeout(tellWaiting, Math.max(0, asked + waitingAfter - Date.now())) };
          held.set(begin, part);
        }
        const wait = retryWaits[Math.min(part.tries++, retryWaits.length - 1)];
        part.timer = setTimeout(() => {
          part.timer = 0;
          readPart(begin, end, part.since);
        }, wait);
      },
    );
  }
  // The connection is back: the parts waiting for their next try are asked for now.
  function retryParts() {
    for (const part of held.values()) {
      if (part.timer) {
        clearTimeout(part.timer);
        part.timer = 0;
        readPart(part.begin, part.end, part.since);
      }
    }
  }
  function stopParts() {
    stopped = true;
    window.removeEventListener('online', retryParts);
    for (const part of held.values()) {
      clearTimeout(part.timer);
      clearTimeout(part.lateTimer);
    }
    held.clear();
  }
  if (!source.data) {
    transport = new PDFDataRangeTransport(source.length, source.initialData);
    transport.requestDataRange = (begin, end) => readPart(begin, end);
    window.addEventListener('online', retryParts);
  }
  const task = getDocument({
    ...(transport ? { range: transport } : { data: source.data }),
    ...pdfjsData,
    disableAutoFetch: true,
    isEvalSupported: false,
  });
  // The reader closed while this was still opening (it may be waiting for a part): nothing
  // more is asked for, and the wait below ends.
  let opening = true;
  signal?.addEventListener('abort', () => {
    if (opening) {
      stopParts();
      task.destroy().catch(() => {});
    }
  });
  const doc = await task.promise.catch((error) => {
    stopParts();
    throw error;
  });
  const count = doc.numPages;

  const eventBus = new EventBus();
  // A link's or the outline's destination may ask for a zoom ("fit this page"); the reader
  // keeps its own fit and zoom, and only goes to the place.
  const linkService = new PDFLinkService({
    eventBus,
    externalLinkTarget: LinkTarget.BLANK,
    externalLinkRel: 'noopener noreferrer',
    ignoreDestinationZoom: true,
  });
  // Search (search() below). The find controller moves to the first match itself and asks
  // the link service which page is showing; it gets one that tells it page 1 and moves
  // nothing, so a search only lists and tints, and a result is shown when it's chosen.
  const finder = new PDFFindController({
    linkService: {
      get pagesCount() {
        return doc.numPages;
      },
      get page() {
        return 1;
      },
      set page(_) {},
    },
    eventBus,
    updateMatchesCountOnProgress: true,
  });
  const viewer = new PDFViewer({
    container: scroller,
    viewer: pagesEl,
    eventBus,
    linkService,
    findController: finder,
    textLayerMode: 1,
    annotationMode: AnnotationMode.ENABLE,
    annotationEditorMode: AnnotationEditorType.DISABLE,
    removePageBorders: true,
  });
  linkService.setViewer(viewer);
  // pdf.js lays the pages out here and draws right after: the reader's look and layout first.
  if (initial) {
    eventBus.on(
      'pagesinit',
      () => {
        applyLook(initial.look);
        applyLayout(initial.width, initial.settings);
      },
      { once: true },
    );
  }
  const ready = new Promise((resolve) => eventBus.on('pagesinit', resolve, { once: true }));
  viewer.setDocument(doc);
  linkService.setDocument(doc);
  await ready;
  pageDrawn = () => {
    const page = viewer.currentPageNumber;
    const first = spreads ? spreadStart(page) : page;
    const shown = spreads && first > 1 && first < count ? [first, first + 1] : [first];
    return shown.every((number) => viewer.getPageView(number - 1)?.renderingState === RenderingStates.FINISHED);
  };
  // The page on screen changed, or one finished drawing, while a part is held up. A page
  // that's drawn ends the waiting at once; one that isn't gets a moment first, since a page
  // whose parts are all here only needs drawing.
  let turnedTimer = 0;
  const whileHeld = () => {
    clearTimeout(turnedTimer);
    if (waiting) {
      tellWaiting();
    } else if (held.size) {
      turnedTimer = setTimeout(tellWaiting, 600);
    }
  };
  eventBus.on('pagechanging', whileHeld);
  eventBus.on('pagerendered', whileHeld);

  // Links the reader follows inside the PDF offer Back; the reader's own jumps (Contents,
  // the scrubber) call pdf.js directly.
  const goToDestination = linkService.goToDestination.bind(linkService);
  const goToPage = linkService.goToPage.bind(linkService);
  linkService.goToDestination = (dest) => {
    onLink?.();
    return goToDestination(dest);
  };
  linkService.goToPage = (page) => {
    onLink?.();
    return goToPage(page);
  };

  // The contents: the outline, flattened in reading order, each entry with its page.
  async function pageIndexOf(dest) {
    try {
      const explicit = typeof dest === 'string' ? await doc.getDestination(dest) : dest;
      const ref = Array.isArray(explicit) ? explicit[0] : null;
      if (Number.isInteger(ref)) {
        return ref;
      }
      return ref && typeof ref === 'object' ? await doc.getPageIndex(ref) : null;
    } catch {
      return null;
    }
  }
  async function walk(items, depth) {
    for (const item of items ?? []) {
      const index = item.dest ? await pageIndexOf(item.dest) : null;
      if (index !== null) {
        outline.push({ id: outline.length, label: item.title?.trim() || 'Untitled', href: item.dest, depth, index });
      }
      await walk(item.items, depth + 1);
    }
  }
  const outline = [];
  await walk(await doc.getOutline().catch(() => null), 0);
  contents = outline;

  // Page labels ("xii", "42") when the PDF has them, else the page numbers.
  const labels = (await doc.getPageLabels().catch(() => null)) ?? null;
  const pages = Array.from({ length: count }, (_, index) => ({ label: labels?.[index]?.trim() || String(index + 1), index }));
  const lastPage = [...pages].reverse().find((p) => /^\d+$/.test(p.label))?.label ?? String(count);

  // Every page weighs the same (the server's formula: pages up to and including this one).
  const sizes = new Array(count).fill(1);
  const sectionStarts = sizes.map((_, i) => (i + 1) / count);

  // The page's text, counted once as it renders, for the reading clock.
  const counted = new Set();
  eventBus.on('pagerendered', async ({ pageNumber, source }) => {
    snap(source?.div);
    if (counted.has(pageNumber)) {
      return;
    }
    counted.add(pageNumber);
    try {
      const page = await doc.getPage(pageNumber);
      const text = await page.getTextContent();
      onText?.(pageNumber - 1, text.items.reduce((sum, item) => sum + (item.str?.replace(/\s+/g, '').length ?? 0), 0));
    } catch {
      // A page that can't give its text counts as none.
    }
  });

  // Search ------------------------------------------------------------------------

  // Built on pdf.js's PDFFindController, whose state is read and set through its
  // underscore fields (_extractTextPromises, _pageContents, _normalizedQuery, _selected,
  // _pageMatches through pageMatches): pdf.js is pinned to the exact version (package.json),
  // and a new one is checked against this first.
  //   chosen     the result jumped to ({ pageIdx, matchIdx }), tinted more strongly; the
  //              controller picks a first match of its own, which is put back to this
  //   limitPage  past the result limit: pages after it keep no matches (no tints)
  const none = { pageIdx: -1, matchIdx: -1 };
  let chosen = none;
  let limitPage = Infinity;
  let searchRun = 0;
  let scrollToChosen = false;
  eventBus.on('updatefindcontrolstate', () => {
    finder._selected.pageIdx = chosen.pageIdx;
    finder._selected.matchIdx = chosen.matchIdx;
  });
  eventBus.on('updatefindmatchescount', () => {
    finder.pageMatches.forEach((matches, index) => {
      if (index > limitPage && matches?.length) {
        dropMatches(index, 0);
      }
    });
  });
  // The limit is reached on this page: no tints on the pages after it (some may have been
  // matched already; the rest drop theirs as they're matched).
  function setLimit(index) {
    limitPage = index;
    finder.pageMatches.forEach((matches, i) => {
      if (i > index && matches?.length) {
        dropMatches(i, 0);
      }
    });
  }
  function dropMatches(index, keep) {
    finder.pageMatches[index].length = keep;
    finder.pageMatchesLength[index].length = keep;
    eventBus.dispatch('updatetextlayermatches', { source: finder, pageIndex: index });
  }
  // The chosen match scrolled into view once its page's text layer shows it (zoomed in or
  // scrolling; a fitted page is already all in view).
  finder.scrollMatchIntoView = ({ element, pageIndex, matchIndex }) => {
    if (!scrollToChosen || !element || pageIndex !== chosen.pageIdx || matchIndex !== chosen.matchIdx) {
      return;
    }
    scrollToChosen = false;
    element.scrollIntoView({ block: scrolled ? 'center' : 'nearest', inline: 'nearest' });
  };

  const settle = () => new Promise((resolve) => setTimeout(resolve, 0));

  async function* search(query, { limit = Infinity } = {}) {
    const run = ++searchRun;
    chosen = none;
    limitPage = Infinity;
    eventBus.dispatch('find', {
      source: null,
      type: 'find',
      query,
      caseSensitive: false,
      entireWord: false,
      highlightAll: true,
      findPrevious: false,
      matchDiacritics: false,
    });
    // The controller starts once the document is set (a moment later).
    while (!finder._extractTextPromises.length) {
      await settle();
      if (run !== searchRun) {
        return;
      }
    }
    let total = 0;
    let text = 0;
    for (let index = 0; index < count; index++) {
      await finder._extractTextPromises[index];
      // Its matches are worked out as its text arrives, just before this.
      await settle();
      if (run !== searchRun) {
        return;
      }
      const content = finder._pageContents[index] ?? '';
      text += content.replace(/\s+/g, '').length;
      const matches = finder.pageMatches[index] ?? [];
      // Where each match is in the page's text (as matched: ligatures spelled out, a word
      // split over a line joined), for its context.
      const spans = matches.length ? (finder.match(finder._normalizedQuery, content, index) ?? []) : [];
      const results = [];
      for (let m = 0; m < matches.length; m++) {
        if (total >= limit) {
          dropMatches(index, m);
          break;
        }
        const span = spans[m];
        const entry = entryOf(index);
        results.push({
          id: total++,
          ref: { pageIdx: index, matchIdx: m },
          heading: entry?.label ?? null,
          headingId: entry?.id ?? null,
          page: pages[index].label,
          excerpt: span ? excerptOf(content, span.index, span.length) : { pre: '', match: query, post: '' },
        });
      }
      if (results.length) {
        yield { results };
      }
      yield { progress: (index + 1) / count };
      if (total >= limit) {
        setLimit(index);
        yield { done: true, limited: true, textless: false };
        return;
      }
    }
    yield { done: true, limited: false, textless: total === 0 && text < minTextPerPage * count };
  }

  // A match's line or so of context: up to 50 characters either side, on word boundaries.
  function excerptOf(content, at, length) {
    const flat = (str) => str.replace(/\s+/g, ' ');
    const before = flat(content.slice(Math.max(0, at - 80), at)).trimStart();
    const after = flat(content.slice(at + length, at + length + 80)).trimEnd();
    const pre = before.length > 50 ? `…${before.slice(-50).replace(/^\S*\s/, '')}` : before;
    const post = after.length > 50 ? `${after.slice(0, 50).replace(/\s\S*$/, '')}…` : after;
    return { pre, match: flat(content.slice(at, at + length)), post };
  }

  // The result to step to from here before one is chosen (foliateBook.js' resultFromHere):
  // onward, the first on the page shown or after it; back, the last before it.
  function resultFromHere(refs, dir) {
    if (last === null) {
      return refs.length ? (dir > 0 ? 0 : refs.length - 1) : -1;
    }
    const first = refs.findIndex((ref) => ref.pageIdx >= last);
    if (dir > 0) {
      return first;
    }
    return first < 0 ? refs.length - 1 : first - 1;
  }

  function goToResult(ref) {
    const before = chosen.pageIdx;
    chosen = { ...ref };
    finder._selected.pageIdx = ref.pageIdx;
    finder._selected.matchIdx = ref.matchIdx;
    scrollToChosen = true;
    goToIndex(ref.pageIdx);
    for (const index of new Set([before, ref.pageIdx])) {
      if (index >= 0) {
        eventBus.dispatch('updatetextlayermatches', { source: finder, pageIndex: index });
      }
    }
  }

  function clearSearch() {
    searchRun++;
    chosen = none;
    limitPage = Infinity;
    if (finder.state) {
      eventBus.dispatch('findbarclose', { source: null });
    }
  }

  // Look and layout ---------------------------------------------------------------

  // The page look for the reading theme (reader/pdfBook.css): as printed (light), paper
  // colored (sepia), inverted (dark and black, Dark pages on) or dimmed (Dark pages off).
  // A page that hasn't drawn yet shows the color the drawn page will have, so nothing
  // flashes: the theme's page color (sepia, inverted), or white paper (as printed; dimmed).
  function applyLook({ theme, settings, colors }) {
    const dark = theme === 'dark' || theme === 'black';
    const look = theme === 'sepia' ? 'sepia' : dark ? (settings.pdfDarkPages ? 'invert' : 'dim') : 'printed';
    scroller.dataset.look = look;
    if (look === 'sepia') {
      const [r, g, b] = rgbOf(colors.page);
      paperMatrix.setAttribute('values', `${r} 0 0 0 0  0 ${g} 0 0 0  0 0 ${b} 0 0  0 0 0 1 0`);
    }
    const white = Math.round(255 * (look === 'dim' ? dimmed : 1));
    if (look === 'printed' || look === 'dim') {
      scroller.style.setProperty('--page-bg-color', `rgb(${white} ${white} ${white})`);
    } else {
      scroller.style.removeProperty('--page-bg-color');
    }
    scroller.style.setProperty('--pdf-dim', String(dimmed));
  }

  // settings: { layout (the one in effect), spreads, animated }. Returns { sideRem }.
  function applyLayout(width, settings) {
    const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
    const wide = width >= 48 * rem;
    const wasScrolled = scrolled;
    scrolled = settings.layout === 'scroll';
    animated = settings.animated;
    // Two pages when the screen is wider than tall, and only one at a time.
    spreads = !scrolled && settings.spreads && scroller.offsetWidth > scroller.offsetHeight;
    // The same page margins as a book's: the status sits in the bottom one, below this area
    // (the room under it is what it already takes of the margin), so a fitted page is where
    // it would be without it.
    const margin = scrolled ? 0 : Math.round((wide ? 3.5 : 2.75) * rem);
    const below = container.getBoundingClientRect().bottom - scroller.getBoundingClientRect().bottom;
    marginTop = margin;
    marginBottom = scrolled ? 0 : Math.max(Math.round(0.5 * rem), Math.round(margin - below));
    scroller.style.setProperty('--pdf-margin-top', `${marginTop}px`);
    scroller.style.setProperty('--pdf-margin-bottom', `${marginBottom}px`);
    scroller.dataset.layout = scrolled ? 'scroll' : 'pages';
    const page = viewer.currentPageNumber;
    const mode = scrolled ? ScrollMode.VERTICAL : ScrollMode.PAGE;
    if (viewer.scrollMode !== mode) {
      viewer.scrollMode = mode;
    }
    const spreadMode = spreads ? SpreadMode.EVEN : SpreadMode.NONE;
    if (viewer.spreadMode !== spreadMode) {
      viewer.spreadMode = spreadMode;
    }
    if (wasScrolled !== scrolled) {
      zoom = 1;
      onZoom?.(zoom);
    }
    refit();
    if (viewer.currentPageNumber !== page) {
      viewer.currentPageNumber = page;
    }
    requestAnimationFrame(snapShown);
    return { sideRem: wide ? 2 : 1.375 };
  }

  // Moves -----------------------------------------------------------------------------

  // With two pages side by side, pdf.js reports the page it went to and then the spread's
  // first page; both are the spread's first page here, so the second is no move.
  // Pages fits each page (or spread) on its own, once pdf.js has moved there.
  eventBus.on('pagechanging', ({ pageNumber }) => {
    if (fitting) {
      return;
    }
    relocate((spreads ? spreadStart(pageNumber) : pageNumber) - 1);
    // Only a page of another size needs a new fit (pdf.js also reports pages while zooming).
    if (!scrolled) {
      queueMicrotask(() => {
        if (Math.abs(fitScale(pageNumber) - fit) > 0.0005) {
          refit(pageNumber);
        }
      });
    }
  });

  function relocate(index) {
    const before = last;
    last = index;
    const entry = entryOf(last);
    onRelocate({
      position: position(),
      reading: !restoring && before !== last,
      chapter: entry?.label ?? null,
      fraction: (last + 1) / count,
      place: { index: last, fraction: 0 },
      tocId: entry?.id ?? null,
      page: pages[last].label,
    });
  }

  function position() {
    return last === null ? null : { resourceIndex: last, progression: 0, anchorKind: 'none', anchor: null };
  }

  // The deepest contents entry at or before a page.
  function entryOf(index) {
    let found = null;
    for (const entry of contents) {
      if (entry.index <= index && (!found || entry.index >= found.index)) {
        found = entry;
      }
    }
    return found;
  }

  // Bookmarks: a page (the spread's first with two pages side by side), its snippet the
  // start of the page's text; in view when it's a page on screen (both of a spread; the
  // current one when scrolling); each in the outline entry at or before its page.
  async function bookmarkHere() {
    const here = position();
    if (!here) {
      return null;
    }
    let text = '';
    try {
      const page = await doc.getPage(here.resourceIndex + 1);
      const content = await page.getTextContent();
      text = content.items.map((item) => (item.str ?? '') + (item.hasEOL ? ' ' : '')).join('');
    } catch {
      // A page that can't give its text: no snippet.
    }
    return { ...here, snippet: snippetOf(text) };
  }

  function bookmarksInView(list) {
    if (last === null) {
      return [];
    }
    const shown = spreads && last > 0 ? [last, last + 1] : [last];
    return list.filter((bookmark) => shown.includes(bookmark.resourceIndex)).map((bookmark) => bookmark.id);
  }

  async function describeBookmarks(list) {
    const found = new Map();
    for (const bookmark of list) {
      const entry = entryOf(bookmark.resourceIndex);
      found.set(bookmark.id, { heading: entry?.label ?? null, headingId: entry?.id ?? null, page: pages[bookmark.resourceIndex]?.label ?? null });
    }
    return found;
  }

  async function quietly(move) {
    restoring = true;
    try {
      await move();
    } finally {
      restoring = false;
    }
  }

  function goToIndex(index) {
    const target = Math.min(count - 1, Math.max(0, index));
    viewer.currentPageNumber = target + 1;
    if (scrolled) {
      viewer.scrollPageIntoView({ pageNumber: target + 1 });
    } else {
      scroller.scrollTo(0, 0);
    }
    // pdf.js reports nothing when the page doesn't change (opening on page 1).
    const shown = spreads ? spreadStart(target + 1) - 1 : target;
    if (last !== shown) {
      relocate(shown);
      if (!scrolled) {
        refit(target + 1);
      }
    }
  }

  // Layout and fit --------------------------------------------------------------------

  // EVEN spreads: page 1 alone, then 2–3, 4–5, as a printed book opens.
  function spreadStart(page) {
    return page <= 1 ? 1 : page - (page % 2);
  }

  // The scale at which a page (or its spread) fits: whole inside the margins (Pages), or the
  // width up to 56rem (Scrolling). With two pages side by side, page 1 alone takes the room
  // of a pair too, so every page shows at one size.
  function fitScale(pageNumber = viewer.currentPageNumber) {
    const view = viewer.getPageView((spreads ? spreadStart(pageNumber) : pageNumber) - 1);
    if (!view?.viewport) {
      return viewer.currentScale || 1;
    }
    const width = view.viewport.width / view.scale;
    const height = view.viewport.height / view.scale;
    const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
    // The whole area, scrollbars included: zoomed in, scrollbars appear, and the fit (what
    // the zoom is relative to) mustn't change with them.
    const availableWidth = scroller.offsetWidth - 2 * sideMargin;
    if (scrolled) {
      return Math.min(availableWidth, maxWidthRem * rem) / width;
    }
    let pairWidth = 0;
    if (spreads) {
      const first = spreadStart(pageNumber);
      const pair = first > 1 && first < count ? viewer.getPageView(first) : null;
      pairWidth = pair?.viewport ? pair.viewport.width / pair.scale : width;
    }
    return Math.min(availableWidth / (width + pairWidth), (scroller.offsetHeight - marginTop - marginBottom) / height);
  }

  // pdf.js answers a new scale by going back to the page it last measured, which during a
  // turn is the page being left: the page is put back after.
  function refit(pageNumber = viewer.currentPageNumber) {
    fit = fitScale(pageNumber);
    const scale = fit * zoom;
    if (Math.abs(viewer.currentScale - scale) <= 0.0005) {
      return;
    }
    fitting = true;
    try {
      viewer.currentScale = scale;
      if (viewer.currentPageNumber !== pageNumber) {
        viewer.currentPageNumber = pageNumber;
      }
    } finally {
      fitting = false;
    }
  }

  function steps() {
    return scrolled ? zoomSteps.scroll : zoomSteps.pages;
  }
  function clampZoom(value) {
    return Math.min(4, Math.max(scrolled ? 0.5 : 1, value));
  }

  // Zooms keeping one point where it is: the pointer's (`origin`, in client coordinates),
  // else the middle of the screen, so what's being looked at stays in view. A gesture (pinch,
  // wheel) stretches the pages while it lasts and draws them sharp once it pauses.
  function setZoom(value, origin, { gesture = false } = {}) {
    const next = clampZoom(value);
    if (Math.abs(next - zoom) < 0.0005) {
      return;
    }
    zoom = next;
    const box = scroller.getBoundingClientRect();
    const point = origin ?? [box.left + box.width / 2, box.top + box.height / 2];
    const anchor = anchorAt(point);
    if (gesture) {
      viewer.updateScale({ scaleFactor: (fit * zoom) / viewer.currentScale, origin: point, drawingDelay: 300 });
    } else {
      viewer.currentScale = fit * zoom;
    }
    // pdf.js keeps the point as if the pages weren't centered; put the same spot of the same
    // page back under it.
    if (anchor) {
      const rect = anchor.page.getBoundingClientRect();
      scroller.scrollLeft += rect.left + anchor.x * rect.width - point[0];
      scroller.scrollTop += rect.top + anchor.y * rect.height - point[1];
    }
    onZoom?.(zoom);
  }

  // Which page a point is on (else the nearest one shown) and where on it, as fractions.
  function anchorAt([x, y]) {
    let best = null;
    for (const page of pagesEl.querySelectorAll('.page')) {
      const rect = page.getBoundingClientRect();
      if (rect.bottom < 0 || rect.top > window.innerHeight || !rect.width) {
        continue;
      }
      const away = Math.hypot(Math.max(rect.left - x, 0, x - rect.right), Math.max(rect.top - y, 0, y - rect.bottom));
      if (!best || away < best.away) {
        best = { page, away, x: (x - rect.left) / rect.width, y: (y - rect.top) / rect.height };
      }
    }
    return best;
  }

  // A page's edges on whole device pixels: a canvas a fraction of a pixel off the grid is
  // drawn blurred, and pdf.js centers pages with auto margins, which can land on a half
  // pixel. Each page moves up and left (never out past the edge, which would add a
  // scrollbar) by under a pixel; when scrolling only sideways (scrolling moves them anyway).
  function snap(page) {
    if (!page) {
      return;
    }
    const dpr = window.devicePixelRatio || 1;
    page.style.translate = '';
    const rect = page.getBoundingClientRect();
    const dx = Math.floor(rect.left * dpr) / dpr - rect.left;
    const dy = scrolled ? 0 : Math.floor(rect.top * dpr) / dpr - rect.top;
    if (dx || dy) {
      page.style.translate = `${dx}px ${dy}px`;
    }
  }
  function snapShown() {
    pagesEl.querySelectorAll('.page:has(canvas)').forEach(snap);
  }

  // Pinch (two fingers) zooms around their middle; pdf.js stretches the pages while the
  // fingers move and draws them sharp once they stop.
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
    setZoom(pinch.zoom * (distance(event.touches) / pinch.distance), middle(event.touches), { gesture: true });
  }
  function onTouchEnd(event) {
    if (event.touches.length < 2) {
      pinch = null;
    }
  }
  // Ctrl / ⌘ + wheel (and a trackpad's pinch, which arrives as one) zooms at the pointer
  // instead of zooming the whole app.
  function onWheel(event) {
    if (!event.ctrlKey && !event.metaKey) {
      return;
    }
    event.preventDefault();
    const delta = event.deltaMode === 1 ? event.deltaY * 16 : event.deltaY;
    setZoom(zoom * Math.exp(-delta / 300), [event.clientX, event.clientY], { gesture: true });
  }

  // The middle mouse button drags the page around (instead of the browser's autoscroll, or
  // pasting on Linux), wherever there's more to see.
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
    if (event.button !== 1) {
      return;
    }
    endPan();
  }
  function endPan() {
    pan = null;
    scroller.classList.remove('panning');
    window.removeEventListener('mousemove', onPanMove);
    window.removeEventListener('mouseup', onPanEnd);
  }
  // A middle click on a link would open it in a new tab.
  const onAuxClick = (event) => event.button === 1 && event.preventDefault();
  scroller.addEventListener('touchstart', onTouchStart, { passive: true });
  scroller.addEventListener('touchmove', onTouchMove, { passive: false });
  scroller.addEventListener('touchend', onTouchEnd, { passive: true });
  scroller.addEventListener('wheel', onWheel, { passive: false });
  scroller.addEventListener('mousedown', onMouseDown);
  scroller.addEventListener('auxclick', onAuxClick);

  // Turns -----------------------------------------------------------------------------

  function atEnd() {
    if (scrolled) {
      return scroller.scrollTop + scroller.clientHeight >= scroller.scrollHeight - 2;
    }
    const page = viewer.currentPageNumber;
    return spreads ? spreadStart(page) === spreadStart(count) : page >= count;
  }

  // The page a turn goes to: the next or previous page, or with two side by side the next or
  // previous pair (pdf.js's own next page moves one page within a pair when it can't see all
  // of the second, as when zoomed in).
  function turnTarget(forward) {
    const page = viewer.currentPageNumber;
    if (!spreads) {
      return Math.min(count, Math.max(1, page + (forward ? 1 : -1)));
    }
    const first = spreadStart(page);
    const next = forward ? (first === 1 ? 2 : first + 2) : Math.max(1, first - 2);
    return Math.min(count, next);
  }

  async function turn(dir) {
    const forward = dir > 0;
    if (scrolled) {
      scroller.scrollBy({ top: (forward ? 1 : -1) * scroller.clientHeight * 0.9, behavior: animated ? 'smooth' : 'auto' });
      return;
    }
    if (forward ? atEnd() : viewer.currentPageNumber <= 1) {
      return;
    }
    // The scrollbar stays out of the turn's pictures (pdfBook.css), and back after.
    scroller.classList.add('turning');
    try {
      await slideTurn({
        slide: forward ? 'left' : 'right',
        animated,
        clip: 'inset(0)',
        shift: scroller.clientWidth,
        // Zoomed, the next page starts at its top, toward the start of a line.
        move: () => {
          viewer.currentPageNumber = turnTarget(forward);
          scroller.scrollTo(0, 0);
        },
      });
    } finally {
      scroller.classList.remove('turning');
    }
  }

  opening = false;
  return {
    // pdf.js lays a right-to-left PDF out the same way; the reader turns forward to the right
    // only for books that say so, which PDFs here don't.
    dir: 'ltr',
    sizes,
    contents,
    pages,
    lastPage,
    sectionStarts,
    position,
    get atEnd() {
      return atEnd();
    },
    // Scrolling: the top and the bottom of the whole PDF (the reader's pull past the end).
    get atSectionStart() {
      return scrolled ? scroller.scrollTop <= 1 : viewer.currentPageNumber <= 1;
    },
    get atSectionEnd() {
      return atEnd();
    },
    start: () => quietly(() => goToIndex(0)).finally(reveal),
    restore: (saved) => quietly(() => goToIndex(saved.resourceIndex)).finally(reveal),
    next: () => turn(1),
    prev: () => turn(-1),
    goToHref: (dest) => goToDestination(dest),
    goToFraction: (total) => goToIndex(placeAt(total).index),
    goToPosition: (saved) => goToIndex(saved.resourceIndex),
    search,
    goToResult,
    resultFromHere,
    clearSearch,
    bookmarkHere,
    bookmarksInView,
    describeBookmarks,
    placeAt,
    pageAt: (total) => pages[placeAt(total).index].label,
    entryAt: (total) => entryOf(placeAt(total).index),
    pageOfEntry: (entry) => pages[entry.index]?.label ?? null,
    // The reader handles swipes (turns when not zoomed in).
    swipes: false,
    minTextRatio: minTextPerPage,
    get zoomed() {
      return !scrolled && zoom > 1.001;
    },
    zoom: {
      get value() {
        return zoom;
      },
      get steps() {
        return steps();
      },
      set: (value) => setZoom(value),
      // A step in or out (Ctrl + / −), or back to fit (Ctrl 0).
      step(dir) {
        const list = steps();
        const next = dir > 0 ? list.find((s) => s > zoom + 0.001) : [...list].reverse().find((s) => s < zoom - 0.001);
        if (next !== undefined) {
          setZoom(next);
        }
      },
      reset: () => setZoom(1),
      // A double tap or click: 2× at that spot, again back to fit.
      toggle: (origin) => setZoom(zoom > 1.001 ? 1 : 2, zoom > 1.001 ? null : origin),
    },
    setLook: applyLook,
    setLayout: applyLayout,
    focus: () => scroller.focus({ preventScroll: true }),
    // pdf.js 6 closes a document through its loading task.
    destroy() {
      scroller.removeEventListener('wheel', onWheel);
      scroller.removeEventListener('touchstart', onTouchStart);
      scroller.removeEventListener('touchmove', onTouchMove);
      scroller.removeEventListener('touchend', onTouchEnd);
      scroller.removeEventListener('mousedown', onMouseDown);
      scroller.removeEventListener('auxclick', onAuxClick);
      endPan();
      clearTimeout(turnedTimer);
      stopParts();
      viewer.setDocument(null);
      linkService.setDocument(null);
      task.destroy().catch(() => {});
      scroller.remove();
    },
  };

  // The page at a fraction of the file (the scrubber): page n covers up to n / count.
  function placeAt(total) {
    const at = Math.min(1, Math.max(0, total));
    return { index: Math.min(count - 1, Math.max(0, Math.ceil(at * count) - 1)), fraction: 0 };
  }
}
