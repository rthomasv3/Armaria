// Words for the dictionary:
// what a selection or a point in the book's text holds, and where it is on screen. A book's
// chapters are each their own iframe, so their rects are moved out by the frame; a PDF's
// text layer is in the page itself.

const maxWords = 3;
const maxLength = 60;

// A selection as a word or a phrase of up to 3 words to look up (the server cleans it the
// same way): spaces collapsed, punctuation around it dropped. Null when it's longer, or
// holds no word at all.
export function lookupText(text) {
  const joined = (text ?? '')
    .trim()
    .split(/\s+/)
    .join(' ')
    .replace(/^[^\p{L}\p{N}]+|[^\p{L}\p{N}]+$/gu, '');
  const words = joined ? joined.split(' ').length : 0;
  return words > 0 && words <= maxWords && joined.length <= maxLength && /\p{L}/u.test(joined) ? joined : null;
}

// The word at a point (client coordinates in `doc`) as a Range, or null when the point isn't
// on a word (the margins, a picture, between lines).
export function wordAt(doc, x, y) {
  let node = null;
  let offset = 0;
  if (doc.caretPositionFromPoint) {
    const position = doc.caretPositionFromPoint(x, y);
    node = position?.offsetNode;
    offset = position?.offset ?? 0;
  } else if (doc.caretRangeFromPoint) {
    const caret = doc.caretRangeFromPoint(x, y);
    node = caret?.startContainer;
    offset = caret?.startOffset ?? 0;
  }
  // 3: a text node (an iframe's Node is its own, but the numbers are the same).
  if (!node || node.nodeType !== 3) {
    return null;
  }
  const segments = new Intl.Segmenter(undefined, { granularity: 'word' }).segment(node.data);
  const segment = segments.containing(Math.min(offset, Math.max(0, node.data.length - 1)));
  if (!segment?.isWordLike) {
    return null;
  }
  const range = doc.createRange();
  range.setStart(node, segment.index);
  range.setEnd(node, segment.index + segment.segment.length);
  // The caret snaps to the nearest text even from the margins: only a point on the word counts.
  return inRange(range, x, y) ? range : null;
}

// Whether a point (client coordinates in the range's document) is on the range's text.
export function inRange(range, x, y) {
  return [...range.getClientRects()].some((r) => x >= r.left - 2 && x <= r.right + 2 && y >= r.top - 2 && y <= r.bottom + 2);
}

// A range's box on the screen (the page's client coordinates).
export function screenRect(range, doc) {
  const box = range.getBoundingClientRect();
  const frame = doc.defaultView?.frameElement?.getBoundingClientRect();
  return new DOMRect(box.left + (frame?.left ?? 0), box.top + (frame?.top ?? 0), box.width, box.height);
}

// Where a point in `doc` is on the screen.
export function screenPoint(event, doc) {
  const frame = doc.defaultView?.frameElement?.getBoundingClientRect();
  return { x: event.clientX + (frame?.left ?? 0), y: event.clientY + (frame?.top ?? 0) };
}

// The looked-up word marked while its definition shows, after the selection itself is
// cleared (on touch the selection brings the system's own menu, which would sit over the
// definition), for a PDF's text layer: a CSS Custom Highlight named `armaria-lookup`, colored
// by pdfBook.css. (Books draw it with foliate's overlayer instead, foliateBook.js' markWord:
// on iOS a removed highlight left traces in a book's frame, which WebKit didn't repaint.)
// Returns a function that removes it; does nothing where highlights aren't supported.
export function tintRange(range) {
  const win = range.startContainer.ownerDocument?.defaultView;
  const registry = win?.CSS?.highlights;
  if (!registry || !win.Highlight) {
    return () => {};
  }
  const highlight = new win.Highlight(range.cloneRange());
  registry.set('armaria-lookup', highlight);
  return () => {
    if (registry.get('armaria-lookup') === highlight) {
      registry.delete('armaria-lookup');
    }
  };
}

// Copies text, over plain HTTP too (the clipboard API needs a secure context: the old way
// there).
export async function copyText(text) {
  try {
    await navigator.clipboard.writeText(text);
  } catch {
    const field = document.createElement('textarea');
    field.value = text;
    document.body.append(field);
    field.select();
    document.execCommand('copy');
    field.remove();
  }
}

// Calls `settled(selection)` once a selection made by touch or a pen inside `within` stops
// changing for a moment (a long press, then each pause while dragging its handles), and
// `cleared()` as soon as `doc` has no selection any more. A mouse's selections are left
// alone: people select while reading to keep their place. `pointerType()` is the kind of
// the latest press. `stop()` removes the listeners.
export function watchTouchSelection(doc, within, { settled, cleared }) {
  let pointer = 'mouse';
  let timer = 0;
  const onDown = (event) => (pointer = event.pointerType);
  const onChange = () => {
    clearTimeout(timer);
    const now = doc.getSelection();
    if (!now || now.isCollapsed) {
      cleared();
      return;
    }
    if (pointer !== 'touch' && pointer !== 'pen') {
      return;
    }
    timer = setTimeout(() => {
      const selection = doc.getSelection();
      if (selection && !selection.isCollapsed && within.contains(selection.anchorNode)) {
        settled(selection);
      }
    }, 250);
  };
  within.addEventListener('pointerdown', onDown, true);
  doc.addEventListener('selectionchange', onChange);
  return {
    pointerType: () => pointer,
    stop() {
      clearTimeout(timer);
      within.removeEventListener('pointerdown', onDown, true);
      doc.removeEventListener('selectionchange', onChange);
    },
  };
}
