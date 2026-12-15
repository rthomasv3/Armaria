// EPUB, MOBI and AZW3 through foliate-js (src/vendor/foliate-js, pinned). The engine
// adapter: foliate's own locations become the
// shared position shape and back, and every move is labelled as reading or not, which
// the write rules (reader/progressWriter.js) depend on.
//
// foliate reports a restore and a jump the same way ('navigation'), and a reflow or a
// resize as 'anchor', so the adapter tags its own restores:
//   page, snap (a swipe), scroll    reading: writes
//   navigation                      reading (a page turn into the next chapter, a link),
//                                   unless it's a restore this adapter started
//   anchor (reflow, resize), selection   never
// A move that leaves the page where it was is never reading, whatever its reason: on touch,
// foliate snaps to the nearest page every time a finger lifts, a plain tap included, and
// reports it as 'snap'. Counted as reading, every tap would write and hide the controls.
import * as CFI from '@/vendor/foliate-js/epubcfi.js';
import { TOCProgress } from '@/vendor/foliate-js/progress.js';
import { searchMatcher } from '@/vendor/foliate-js/search.js';
import { textWalker } from '@/vendor/foliate-js/text-walker.js';
import '@/vendor/foliate-js/view.js';
import { snippetOf } from './bookmarks.js';
import { slideTurn } from './pageTurn.js';
import { textLengthOf } from './readingSpeed.js';
import { prepareFont } from './readingFonts.js';
import { bookCss, bookLayout, keepBookAlignment } from './readingStyle.js';

const readingReasons = new Set(['page', 'snap', 'scroll', 'navigation']);

// The engine adapter's shape, shared with reader/pdfBook.js (the reader screen only ever
// sees this): opens `file` (a File) in `container`.
//   onRelocate({ position, reading, chapter, fraction, place, tocId, page })  every move:
//     `reading` says whether it should be written, `place` is { index, fraction } within the
//     section, `tocId` the contents entry it's in, `page` the print page's label
//   onDocument(doc)        each chapter document as it loads (its own input listeners)
//   onText(index, length)  a section's characters of text, for the reading clock
//   onLink()               an internal link is about to be followed (the reader offers Back)
// Search in book:
//   search(query, { limit })  an async generator, through the book in order: yields
//     { progress } (0-1), { results: [{ id, ref, heading, headingId, page, excerpt }] } (a batch
//     found; excerpt { pre, match, post }) and last { done: true, limited, textless }; stops
//     at `limit` results. Stopping it (return()) stops the search. Every result is tinted on
//     the page; a new search clears the last one's.
//   goToResult(ref)   jumps to a result (navigation, so it writes) and tints it more strongly
//   resultFromHere(refs, dir)  before a result is chosen, which to step to from what's on
//                     screen: the index into `refs` (in book order) of the first at or after
//                     its start (dir 1, a result in view counts) or the last before it (dir
//                     -1); -1 for none
//   clearSearch()     the tints go
// The dictionary:
//   markWord(range)   tints a range in a chapter's document (the looked-up word) until the
//                     function it returns is called
// Bookmarks:
//   bookmarkHere()            the start of what's on screen (a position) with its snippet
//   bookmarksInView(list)     the ids of those inside what's on screen
//   describeBookmarks(list)   a Map of id -> { heading, headingId, page }: the contents
//                             entry and print page each is in (async)
export async function openFoliateBook(container, file, { onRelocate, onDocument, onText, onLink }) {
  // The look last set (a font fetched later is only applied if it's still the one).
  let lastLook = null;
  const view = document.createElement('foliate-view');
  view.className = 'block size-full';
  container.append(view);
  await view.open(file);
  const { book } = view;
  const sizes = book.sections.map((section) => section.size ?? 0);
  const totalSize = sizes.reduce((sum, size) => sum + size, 0);
  // Where each section starts through the whole file (the same figures as the percentage).
  const sectionStarts = [];
  sizes.reduce((before, size) => {
    sectionStarts.push(totalSize ? before / totalSize : 0);
    return before + size;
  }, 0);

  // The contents, flattened in reading order: { id, label, href, depth, index } (index:
  // its section; null when it doesn't resolve). foliate gave each entry its id on opening;
  // the relocate's entry is matched by it.
  const sectionIndex = (href) => {
    const index = view.resolveNavigation(href)?.index;
    return Number.isInteger(index) && index >= 0 ? index : null;
  };
  const contents = [];
  const walk = (items, depth) => {
    for (const item of items ?? []) {
      contents.push({ id: item.id ?? contents.length, label: item.label?.trim() || 'Untitled', href: item.href, depth, index: sectionIndex(item.href) });
      walk(item.subitems, depth + 1);
    }
  };
  walk(book.toc, 0);
  // The print page list: { label, index } in order (EPUB page-list / NCX pageList).
  const pages = (book.pageList ?? []).map((item) => ({ label: item.label?.trim() ?? '', index: sectionIndex(item.href) }));
  // "of 480": the last page that's a number.
  const lastPage = [...pages].reverse().find((p) => /^\d+$/.test(p.label))?.label ?? null;

  let restoring = false;
  let last = null;
  // Search: each result's tint on the page (by its CFI) and the section it's in; the one
  // jumped to is tinted more strongly. foliate draws a section's tints when it loads it.
  const searchMarks = new Map();
  let currentMark = null;
  // The looked-up word's tint ({ cfi, index }), while its definition shows.
  let wordMark = null;
  // Counts searches, so one that was stopped (or cleared) while it waited adds nothing.
  let searchRun = 0;
  let markColor = 'currentColor';

  view.addEventListener('load', ({ detail }) => {
    keepBookAlignment(detail.doc);
    onDocument?.(detail.doc);
    onText?.(detail.index, textLengthOf(detail.doc));
  });
  // Links to other places in the book (foliate follows them; links out open a new tab).
  view.addEventListener('link', () => onLink?.());

  // Search tints and the looked-up word's (markWord): drawn by foliate's overlayer over the
  // text, redrawn as it lays pages out. (A CSS Custom Highlight left traces on iOS when
  // removed: WebKit didn't repaint where it had been.)
  view.addEventListener('create-overlay', ({ detail }) => {
    for (const [cfi, index] of searchMarks) {
      if (index === detail.index) {
        mark(cfi);
      }
    }
    if (wordMark && wordMark.index === detail.index) {
      mark(wordMark.cfi);
    }
  });
  view.addEventListener('draw-annotation', ({ detail }) => {
    const cfi = detail.annotation.value;
    if (cfi === wordMark?.cfi) {
      detail.draw(tint, { color: markColor, opacity: 0.35 });
    } else if (searchMarks.has(cfi)) {
      detail.draw(tint, { color: markColor, opacity: cfi === currentMark ? 0.42 : 0.18 });
    }
  });

  // The paginator's own event carries the reason; view.js handles it first (it listened
  // first), so view.lastLocation already has this move's CFI and chapter.
  view.renderer.addEventListener('relocate', ({ detail }) => {
    const location = view.lastLocation;
    const before = last;
    last = {
      index: detail.index,
      // The paginator's first report as a chapter is laid out can come from a division by
      // no pages or no height: not a number, which would reach the time left as "NaN h".
      fraction: Number.isFinite(detail.fraction) ? detail.fraction : 0,
      // The share of the section on screen (pages; scrolling doesn't say).
      size: Number.isFinite(detail.size) ? detail.size : 0,
      cfi: location?.cfi ?? null,
      // What's on screen.
      range: detail.range ?? null,
      chapter: location?.tocItem?.label?.trim() || null,
    };
    onRelocate({
      position: position(),
      reading: !restoring && readingReasons.has(detail.reason) && moved(before, last),
      chapter: last.chapter,
      fraction: totalFraction(),
      place: { index: last.index, fraction: last.fraction },
      tocId: location?.tocItem?.id ?? null,
      page: location?.pageItem?.label?.trim() || null,
    });
  });

  function moved(before, now) {
    return !before || before.index !== now.index || before.fraction !== now.fraction || before.cfi !== now.cfi;
  }

  // foliate shows one section at a time, laid out with a blank page before and after its
  // text, and loads the next section only once a turn has slid onto that blank page: the
  // slide shows an empty page and the new text pops in after it (and, with no animation,
  // the old page flashes to blank first). So a turn that leaves the section (from its last
  // page forward, its first page back) runs inside a View Transition: the browser keeps a
  // picture of the current page on screen while foliate loads the next section with its
  // own slide off, then the picture slides out as the new page slides in, in the turn's
  // direction (BookReader's CSS; swapped without moving when the page-turn animation is
  // off or the reader asks for reduced motion). Without View Transitions it turns as
  // before. (foliate doesn't watch `animated`, so taking it off lays nothing out again.)
  //
  // The scrolling layout is one section at a time too: each scrolls on its own, and
  // foliate's next / prev scroll a screen, moving to the next section (its top) or the
  // previous one (its end) only from the very end of this one. Those moves get the same
  // transition, sliding up or down.
  async function turn(dir) {
    const renderer = view.renderer;
    const forward = dir > 0;
    const scrolled = renderer.scrolled;
    // Leaving this section for another one: not at either end of the book, where foliate
    // stays put (and the transition would slide the same page back in).
    const atEdge = forward ? atSectionEnd() : atSectionStart();
    const atBookEnd = forward ? renderer.atEnd : renderer.atStart;
    if (!atEdge || atBookEnd) {
      return forward ? view.next() : view.prev();
    }
    const animated = renderer.hasAttribute('animated');
    // Like foliate's own turn, the pages move within the text area and by its size (one
    // page or spread; one screen when scrolling): foliate centers that area in the
    // paginator, `renderer.size` wide (when scrolling it's the whole paginator, and
    // `renderer.size` is its height). The pictures are of the whole book area
    // (`container`), so they're clipped to it.
    const area = container.getBoundingClientRect();
    const paginator = renderer.getBoundingClientRect();
    const width = scrolled ? paginator.width : renderer.size;
    const left = paginator.left - area.left + (paginator.width - width) / 2;
    const right = area.width - left - width;
    return slideTurn({
      // Which way the page moves on screen: forward goes left (up when scrolling), except
      // sideways in a right-to-left book.
      slide: scrolled ? (forward ? 'up' : 'down') : forward !== (book.dir === 'rtl') ? 'left' : 'right',
      animated,
      clip: `inset(0 ${right}px 0 ${left}px)`,
      shift: renderer.size,
      // foliate doesn't watch `animated`, so taking it off lays nothing out again.
      move: async () => {
        renderer.removeAttribute('animated');
        try {
          await (forward ? view.next() : view.prev());
        } finally {
          if (animated) {
            renderer.setAttribute('animated', '');
          }
        }
      },
    });
  }

  // Whether this section shows its first or last page (scrolling: its top or bottom).
  function atSectionStart() {
    const renderer = view.renderer;
    return renderer.scrolled ? renderer.start <= 1 : renderer.page <= 1;
  }

  function atSectionEnd() {
    const renderer = view.renderer;
    return renderer.scrolled ? renderer.end >= renderer.viewSize - 2 : renderer.page >= renderer.pages - 2;
  }

  function position() {
    return last
      ? {
          resourceIndex: last.index,
          progression: clamp(last.fraction),
          anchorKind: last.cfi ? 'cfi' : 'none',
          anchor: last.cfi ?? null,
        }
      : null;
  }

  // Through the whole file by section sizes: the server's formula, so the figure shown
  // while reading matches the one it stores.
  function totalFraction() {
    if (!last || !totalSize) {
      return null;
    }
    let before = 0;
    for (let i = 0; i < last.index; i++) {
      before += sizes[i];
    }
    return clamp((before + sizes[last.index] * clamp(last.fraction)) / totalSize);
  }

  // A saved position: the anchor when there is one (same file only), else the section and
  // the fraction through it.
  function goToPosition(saved) {
    return saved.anchorKind === 'cfi' && saved.anchor
      ? view.goTo(saved.anchor)
      : view.renderer.goTo({ index: saved.resourceIndex, anchor: saved.progression });
  }

  // The section and the fraction through it at a fraction of the whole file.
  function placeAt(total) {
    const at = clamp(total);
    let index = 0;
    while (index < sizes.length - 1 && (sectionStarts[index + 1] <= at || !sizes[index])) {
      index++;
    }
    const share = totalSize ? sizes[index] / totalSize : 0;
    return { index, fraction: share ? clamp((at - sectionStarts[index]) / share) : 0 };
  }

  // Search ------------------------------------------------------------------------

  // The contents entry and the print page a match is in, found as foliate finds the current
  // place's (made on the first search).
  let where = null;
  async function whereFinder() {
    if (!where) {
      where = { toc: null, pages: null };
      if (book.splitTOCHref && book.getTOCFragment) {
        const init = async (toc) => {
          const progress = new TOCProgress();
          await progress.init({ toc, ids: book.sections.map((s) => s.id), splitHref: book.splitTOCHref.bind(book), getFragment: book.getTOCFragment.bind(book) });
          return progress;
        };
        where.toc = await init(book.toc ?? []);
        where.pages = book.pageList?.length ? await init(book.pageList) : null;
      }
    }
    return where;
  }

  // Tints a result in a loaded section (one not loaded yet gets it when it loads).
  function mark(cfi) {
    view.addAnnotation({ value: cfi }).catch(() => {});
  }
  const loaded = (index) => view.renderer.getContents().some((c) => c.index === index);

  function clearSearch() {
    searchRun++;
    const marks = [...searchMarks.keys()];
    searchMarks.clear();
    currentMark = null;
    for (const cfi of marks) {
      // The looked-up word keeps its own tint.
      if (cfi === wordMark?.cfi) {
        mark(cfi);
        continue;
      }
      view.deleteAnnotation({ value: cfi }).catch(() => {});
    }
  }

  async function* search(query, { limit = Infinity } = {}) {
    clearSearch();
    const run = searchRun;
    const { toc, pages: pageProgress } = await whereFinder();
    const matcher = searchMatcher(textWalker, { defaultLocale: view.language?.canonical || 'en' });
    const sections = book.sections;
    let count = 0;
    let text = 0;
    let searched = 0;
    for (const [index, section] of sections.entries()) {
      if (!section.createDocument) {
        continue;
      }
      const doc = await section.createDocument();
      if (run !== searchRun) {
        return;
      }
      searched++;
      text += textLengthOf(doc);
      const results = [];
      for (const { range, excerpt } of matcher(doc, query)) {
        if (count >= limit) {
          break;
        }
        const cfi = view.getCFI(index, range);
        const entry = toc?.getProgress(index, range) ?? null;
        searchMarks.set(cfi, index);
        if (loaded(index)) {
          mark(cfi);
        }
        results.push({
          id: count++,
          ref: cfi,
          heading: entry?.label?.trim() || null,
          headingId: entry?.id ?? null,
          page: pageProgress?.getProgress(index, range)?.label?.trim() || null,
          excerpt: wholeWords(excerpt),
        });
      }
      if (results.length) {
        yield { results };
      }
      yield { progress: (index + 1) / sections.length };
      if (count >= limit) {
        yield { done: true, limited: true, textless: false };
        return;
      }
    }
    // Next to no text (pictures only): nothing to search.
    yield { done: true, limited: false, textless: count === 0 && text < 40 * Math.max(1, searched) };
  }

  async function goToResult(cfi) {
    const before = currentMark;
    currentMark = cfi;
    if (before && searchMarks.has(before)) {
      mark(before);
    }
    await view.goTo(cfi);
    mark(cfi);
  }

  // The looked-up word, tinted while its definition shows (its selection is cleared, so the
  // system's own menu over it goes). Returns a function that removes the tint; a search
  // match at the same place gets its own tint back.
  function markWord(range) {
    const contents = view.renderer.getContents().find((c) => c.doc === range.startContainer.ownerDocument);
    if (!contents) {
      return () => {};
    }
    clearWordMark();
    const cfi = view.getCFI(contents.index, range);
    wordMark = { cfi, index: contents.index };
    mark(cfi);
    return () => {
      if (wordMark?.cfi === cfi) {
        clearWordMark();
      }
    };
  }

  function clearWordMark() {
    const cfi = wordMark?.cfi;
    wordMark = null;
    if (!cfi) {
      return;
    }
    if (searchMarks.has(cfi)) {
      mark(cfi);
    } else {
      view.deleteAnnotation({ value: cfi }).catch(() => {});
    }
  }

  // The result to step to from here before one is chosen (results in book order): onward,
  // the first that starts at or after the start of what's on screen (one in view counts);
  // back, the last that starts before it. -1 when there's none.
  function resultFromHere(refs, dir) {
    let from = null;
    try {
      from = last?.cfi ? CFI.collapse(last.cfi) : null;
    } catch {
      from = null;
    }
    if (!from) {
      return refs.length ? (dir > 0 ? 0 : refs.length - 1) : -1;
    }
    const after = (cfi) => {
      try {
        return CFI.compare(CFI.collapse(cfi), from) >= 0;
      } catch {
        return false;
      }
    };
    const first = refs.findIndex(after);
    if (dir > 0) {
      return first;
    }
    return first < 0 ? refs.length - 1 : first - 1;
  }

  // Bookmarks ---------------------------------------------------------------------

  // The place a position write would send, and the text it starts with.
  function bookmarkHere() {
    const here = position();
    if (!here) {
      return null;
    }
    const range = last.range;
    let midWord = false;
    if (range?.startContainer?.nodeType === Node.TEXT_NODE && range.startOffset > 0) {
      midWord = /\S/.test(range.startContainer.data[range.startOffset - 1] ?? '');
    }
    return { ...here, snippet: snippetOf(range?.toString(), { midWord }) };
  }

  // A bookmark is in view when its start falls between the start and the end of what's on
  // screen (its CFI, a range); one without an anchor, when its fraction of the section does.
  function bookmarksInView(list) {
    if (!last) {
      return [];
    }
    let from = null;
    let to = null;
    try {
      if (last.cfi) {
        from = CFI.collapse(last.cfi);
        to = CFI.collapse(last.cfi, true);
      }
    } catch {
      from = to = null;
    }
    return list
      .filter((bookmark) => {
        if (bookmark.anchorKind === 'cfi' && bookmark.anchor && from) {
          try {
            const at = CFI.collapse(bookmark.anchor);
            return CFI.compare(at, from) >= 0 && CFI.compare(at, to) <= 0;
          } catch {
            return false;
          }
        }
        const end = last.fraction + last.size;
        return bookmark.resourceIndex === last.index && bookmark.progression >= last.fraction - 1e-6 && bookmark.progression <= end + 1e-6;
      })
      .map((bookmark) => bookmark.id);
  }

  // The contents entry and print page each bookmark's start is in, found as foliate finds
  // the current place's, in the section's document (made once per section).
  async function describeBookmarks(list) {
    const docs = new Map();
    const found = new Map();
    for (const bookmark of list) {
      let tocItem = null;
      let pageItem = null;
      try {
        if (bookmark.anchorKind === 'cfi' && bookmark.anchor) {
          const { index, anchor } = view.resolveCFI(CFI.collapse(bookmark.anchor));
          if (!docs.has(index)) {
            docs.set(index, await book.sections[index].createDocument());
          }
          ({ tocItem, pageItem } = view.getProgressOf(index, anchor(docs.get(index))));
        }
      } catch {
        // A spot that can't be found: its section's entry below.
      }
      const entry = tocItem ? { id: tocItem.id, label: tocItem.label } : entryOfSection(bookmark.resourceIndex);
      found.set(bookmark.id, {
        heading: entry?.label?.trim() || null,
        headingId: entry?.id ?? null,
        page: pageItem?.label?.trim() || null,
      });
    }
    return found;
  }

  // The last contents entry that starts at or before a section.
  function entryOfSection(index) {
    let found = null;
    for (const entry of contents) {
      if (entry.index !== null && entry.index <= index && (!found || entry.index > found.index)) {
        found = entry;
      }
    }
    return found;
  }

  // Moves that aren't reading: opening, restoring a saved place, catching up with
  // another device.
  async function quietly(move) {
    restoring = true;
    try {
      await move();
    } finally {
      restoring = false;
    }
  }

  return {
    // 'ltr' or 'rtl' (page-progression-direction): which side turns forward.
    dir: book.dir === 'rtl' ? 'rtl' : 'ltr',
    // Byte size of each section: a MOBI or AZW3 file's resource list for the server.
    sizes,
    position,
    totalFraction,
    get atEnd() {
      return view.renderer.atEnd;
    },
    // This section's first / last page (scrolling: its top / bottom): where a turn moves on
    // to another section.
    get atSectionStart() {
      return atSectionStart();
    },
    get atSectionEnd() {
      return atSectionEnd();
    },
    contents,
    pages,
    lastPage,
    sectionStarts,
    placeAt,
    // The print page a contents entry starts on: the first page in its section, for an entry
    // that starts its section (one further in has no page we can tell).
    pageOfEntry(entry) {
      if (!pages.length || entry.index === null || entry.href?.includes('#')) {
        return null;
      }
      return pages.find((p) => p.index === entry.index)?.label ?? null;
    },
    // The print page at a fraction of the file, estimated (the page list says only which
    // section each page is in, so they're spread evenly through it): the scrubber's label.
    pageAt(total) {
      const { index, fraction } = placeAt(total);
      const here = pages.filter((p) => p.index === index);
      if (here.length) {
        return here[Math.min(here.length - 1, Math.floor(fraction * here.length))].label;
      }
      return [...pages].reverse().find((p) => p.index !== null && p.index < index)?.label ?? null;
    },
    // The contents entry a fraction of the file is in (by section; within a section the
    // first entry in it): the scrubber's label.
    entryAt: (total) => entryOfSection(placeAt(total).index),
    // Jumps a reader makes (Contents, the scrubber, Back): navigation, so they write.
    goToHref: (href) => view.goTo(href),
    goToFraction(total) {
      const { index, fraction } = placeAt(total);
      return view.renderer.goTo({ index, anchor: fraction });
    },
    goToPosition,
    search,
    goToResult,
    resultFromHere,
    clearSearch,
    markWord,
    bookmarkHere,
    bookmarksInView,
    describeBookmarks,
    // The start of the book: the first page of text, as foliate picks it.
    start: () => quietly(() => view.renderer.next()),
    // A saved position: the anchor when there is one (same file only), else the section
    // and the fraction through it. Never the total: that's the server's whole-book figure
    // (null until it has indexed the file), not a place in the text.
    restore: (saved) => quietly(() => goToPosition(saved)),
    next: () => turn(1),
    prev: () => turn(-1),
    // foliate turns pages on a swipe itself.
    swipes: true,
    // Any text at all counts (a book is never a scan).
    minTextRatio: 0,
    // The reading look: the theme's colors and the text settings, as CSS in the book's
    // documents.
    setLook(look) {
      const { colors, settings } = look;
      lastLook = look;
      view.renderer.setStyles(bookCss(colors, settings));
      // A font picked now is fetched from the page (readingFonts.js), then set again.
      prepareFont(settings.font).then((fresh) => {
        if (fresh && lastLook === look) {
          view.renderer.setStyles(bookCss(colors, settings));
        }
      });
      // Search tints are the accent (the selection's color); drawn again in the new one.
      if (markColor !== colors.link) {
        markColor = colors.link;
        for (const cfi of searchMarks.keys()) {
          if (loaded(searchMarks.get(cfi))) {
            mark(cfi);
          }
        }
      }
    },
    // The layout for the reader's width and settings (`layout` already the one in effect).
    // Each changed attribute lays the book out again, so only changes are set. Returns
    // { sideRem }: the side margin, for what sits in the margins (the reading status).
    setLayout(width, settings) {
      const layout = bookLayout(width, settings);
      const renderer = view.renderer;
      const set = (name, value) => renderer.getAttribute(name) !== value && renderer.setAttribute(name, value);
      set('flow', layout.scrolled ? 'scrolled' : 'paginated');
      set('margin', `${layout.blockMargin}px`);
      set('gap', `${layout.gapPercent.toFixed(3)}%`);
      set('max-inline-size', `${layout.maxInlineSize}px`);
      set('max-column-count', layout.spreads ? '2' : '1');
      renderer.toggleAttribute('animated', layout.animated);
      return { sideRem: layout.sideRem };
    },
    destroy() {
      view.close();
      view.remove();
    },
  };
}

const clamp = (n) => Math.min(1, Math.max(0, Number.isFinite(n) ? n : 0));

// A result's context starts and ends on whole words (foliate cuts it at 50 characters).
function wholeWords({ pre, match, post }) {
  return {
    pre: pre.startsWith('…') ? pre.replace(/^…\S*\s+/, '…') : pre,
    match,
    post: post.endsWith('…') ? post.replace(/\s+\S*…$/, '…') : post,
  };
}

// A search result's tint (foliate's overlayer calls it with the match's rectangles): a
// see-through box over each line of it.
function tint(rects, { color, opacity }) {
  const svg = 'http://www.w3.org/2000/svg';
  const group = document.createElementNS(svg, 'g');
  group.setAttribute('fill', color);
  group.setAttribute('fill-opacity', String(opacity));
  for (const { left, top, height, width } of rects) {
    const box = document.createElementNS(svg, 'rect');
    box.setAttribute('x', left);
    box.setAttribute('y', top);
    box.setAttribute('width', width);
    box.setAttribute('height', height);
    box.setAttribute('rx', 2);
    group.append(box);
  }
  return group;
}
