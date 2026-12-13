// What the book looks like: the CSS put into its documents (they're iframes, so the app's
// own stylesheet doesn't reach them) and the paginator's layout, both from this device's
// reading settings (stores/readingSettings.js). One set of settings for every screen:
// margins and two pages side by side
// follow the width the reader has.
import { fontCss } from './readingFonts.js';

// Line height for each line spacing.
export const lineHeights = { tight: 1.4, normal: 1.6, loose: 1.85 };

// Side margins in rem for each choice: phones, and from 48rem wide.
export const sideMargins = { narrow: [0.875, 2.5], normal: [1.375, 4], wide: [2.25, 6.5] };

// The longest line for each choice, in em of text at 100% (it grows with the text size). On
// a wide screen this, not the side margin, is what sets the space beside the text: at 1024
// px wide and 110% the side margins are all narrower than the room the line leaves.
export const lineLengths = { narrow: 44, normal: 36, wide: 30 };

// Alignment. Left and Justified replace what the book gives its text (left, justified or
// nothing at all), in every book: plenty of them set an alignment on each paragraph, so a
// setting the book could override would do nothing there. What the book centers or sets to
// the right is meant (a scene break, a dedication, a signature, centered verse) and stays.
// CSS can't ask what an element's alignment would have been, so keepBookAlignment marks
// those elements as each document loads and the rule in bookCss skips them.
const alignedTags = 'p, li, blockquote, dd';
const keptAttribute = 'data-armaria-keeps-align';
const markedAttribute = 'data-armaria-align-marked';
const keptAlignments = new Set(['center', 'right', 'end', '-webkit-center', '-webkit-right']);

// Marks what the book centers or sets to the right in a document that has just loaded,
// before it's laid out. However the book did it (a class, an inline style, an align
// attribute, a centered parent), the browser's answer covers it. The alignment rule waits
// for the mark on the root, so the answers here are the book's own even though bookCss is
// already in the document.
export function keepBookAlignment(doc) {
  const root = doc.documentElement;
  const view = doc.defaultView;
  if (!root || !view) {
    return;
  }
  // foliate loads a document in a hidden frame, and Firefox answers nothing about styles in
  // a frame that isn't shown: shown just for this, as foliate itself does next to read the
  // direction.
  const frame = view.frameElement;
  const display = frame?.style.display;
  if (frame) {
    frame.style.display = 'block';
  }
  try {
    // All the answers first, then the marks: a mark changes the document, and asking again
    // after each one would have the browser work every style out again.
    const elements = doc.querySelectorAll(alignedTags);
    const kept = [];
    for (const element of elements) {
      if (keptAlignments.has(view.getComputedStyle(element).textAlign)) {
        kept.push(element);
      }
    }
    for (const element of kept) {
      element.setAttribute(keptAttribute, '');
    }
  } finally {
    if (frame) {
      frame.style.display = display;
    }
    root.setAttribute(markedAttribute, '');
  }
}

// The book's CSS. colors: { page, ink, link, scheme ('light' | 'dark') }, taken from the
// reader's own tokens so the page matches the bars around it. A font or alignment of
// 'book' leaves the book's own.
export function bookCss(colors, settings) {
  const hyphens = settings.hyphenate ? 'auto' : 'manual';
  const font = fontCss(settings.font);
  const align =
    settings.align === 'book'
      ? ''
      : `:root[${markedAttribute}] :is(${alignedTags}):not([${keptAttribute}]) { text-align: ${settings.align} !important; }`;
  return `
    ${font?.rules ?? ''}
    html { color-scheme: ${colors.scheme}; font-size: ${(112.5 * settings.size) / 100}% !important; }
    html, body { background: ${colors.page} !important; color: ${colors.ink} !important; }
    body * { color: inherit !important; background-color: transparent !important; border-color: currentColor; }
    a:link, a:visited, a:link *, a:visited * { color: ${colors.link} !important; }
    ${font ? `body, body :not(pre, code, kbd, samp, tt, pre *, code *) { font-family: ${font.family} !important; }` : ''}
    p, li, blockquote, dd {
      line-height: ${lineHeights[settings.spacing] ?? lineHeights.normal} !important;
      -webkit-hyphens: ${hyphens} !important;
      hyphens: ${hyphens} !important;
      widows: 2;
      orphans: 2;
    }
    ${align}
    img, svg, video { max-width: 100%; height: auto; }
    pre { white-space: pre-wrap !important; }
  `;
}

// The paginator's layout for a reading area `width` CSS pixels wide (foliate takes
// pixels and percentages). Phones get narrower side margins than wider screens, and a
// line is at most the margin choice's line length (Normal about 36em of text).
export function bookLayout(width, settings) {
  const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
  const wide = width >= 48 * rem;
  const margins = sideMargins[settings.margins] ? settings.margins : 'normal';
  const side = sideMargins[margins][wide ? 1 : 0] * rem;
  return {
    // The side margin in rem, for what sits in the margins (the reading status).
    sideRem: side / rem,
    blockMargin: Math.round((wide ? 3.5 : 2.75) * rem),
    // foliate's gap is the space between columns as a percent of the width, and half of
    // it on each outer side.
    gapPercent: Math.min(40, ((2 * side) / Math.max(width, 1)) * 100),
    maxInlineSize: Math.round(lineLengths[margins] * 18 * (settings.size / 100) * (rem / 16)),
    scrolled: settings.layout === 'scroll',
    spreads: settings.spreads,
    animated: settings.animated,
  };
}
