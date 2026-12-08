// Reading speed and time left.
//
// The speed is the reader's own, in characters of text a minute, so it carries from book to
// book. It's measured in stretches, the same way in both layouts: a stretch ends at each
// reading move (a page turn; when scrolling, foliate reports the place once the scrolling
// settles) and adds the text moved past since the last one, forward only, and the time it
// took. Not counted: gaps over 3 minutes (stepped away), jumps (Contents, the scrubber, a
// link to a far chapter, another device's place) and stretches more than 3x faster than the
// current speed (flipping or skimming). A running average over the last hour or so of
// reading, so it settles and then follows slow changes.
//
// Book sizes are in bytes (each section's size, the same figures as the percentage): each
// chapter's text is counted when it loads, and the text-to-bytes ratio of the chapters
// loaded so far stands in for the rest, so time left in the book needs no other chapter.
// A PDF's sections are its pages, each of size 1, so the ratio is characters per page. A
// scanned PDF has (almost) no text on its pages: no time left, nothing measured or sent.

// About 250 words a minute, until a few minutes of reading are measured. The server has the
// same figures (Services/ReadingTime.cs).
export const defaultCharsPerMinute = 1400;
const warmUpMinutes = 3;
const awayMs = 3 * 60_000;
const skimFactor = 3;
// The weight of what's already measured stops growing at an hour, so the average follows.
const memoryMinutes = 60;

// The characters of text in a chapter's document (runs of white space count as one).
export function textLengthOf(doc) {
  return (doc?.body?.textContent ?? '').replace(/\s+/g, ' ').trim().length;
}

// "Less than a minute", "9 min", "1 h 25 min" (to 5 minutes over an hour), "12 h" (whole
// hours over 10).
export function durationText(minutes) {
  if (minutes < 1) {
    return 'Less than a minute';
  }
  if (minutes < 59.5) {
    return `${Math.round(minutes)} min`;
  }
  if (minutes >= 600) {
    return `${Math.round(minutes / 60)} h`;
  }
  const rounded = Math.round(minutes / 5) * 5;
  const hours = Math.floor(rounded / 60);
  const rest = rounded % 60;
  return rest ? `${hours} h ${rest} min` : `${hours} h`;
}

// "9 min left in chapter", "Less than a minute left in book".
export function timeLeftText(minutes, where) {
  return minutes === null || minutes === undefined ? null : `${durationText(minutes)} left in ${where}`;
}

// sizes: each section's size (bytes; 1 per PDF page). initial: the server's
// { charsPerMinute, minutes } or null. minRatio: below this much text per size unit, the
// file has no text to time (a scanned PDF). textless: nothing to time at all (a comic).
export function createReadingClock(sizes, initial, { minRatio = 0, textless = false } = {}) {
  const chars = new Map();
  let charsPerMinute = initial?.charsPerMinute ?? defaultCharsPerMinute;
  let minutes = initial?.minutes ?? 0;
  let checkpoint = null;
  let furthest = null;
  let changed = false;

  // Characters per byte from the chapters loaded so far (1 until one has loaded).
  function ratio() {
    let text = 0;
    let bytes = 0;
    for (const [index, length] of chars) {
      text += length;
      bytes += sizes[index] ?? 0;
    }
    return bytes > 0 ? text / bytes : null;
  }

  function charsIn(index) {
    return chars.get(index) ?? (sizes[index] ?? 0) * (ratio() ?? 1);
  }

  const ahead = (a, b) => a.index > b.index || (a.index === b.index && a.fraction > b.fraction);

  // Text between two places (a before b), when b is in the same chapter or the next one.
  function between(a, b) {
    if (b.index === a.index) {
      return (b.fraction - a.fraction) * charsIn(a.index);
    }
    if (b.index === a.index + 1) {
      return (1 - a.fraction) * charsIn(a.index) + b.fraction * charsIn(b.index);
    }
    return null;
  }

  // Whether the file has text to time: unknown (true) until something has loaded.
  function hasText() {
    if (textless) {
      return false;
    }
    const r = ratio();
    return r === null || r >= minRatio;
  }

  function effective() {
    return minutes >= warmUpMinutes ? charsPerMinute : defaultCharsPerMinute;
  }

  // Characters from a place to the end of section `endIndex - 1`.
  function charsUntil(place, endIndex) {
    let total = (1 - place.fraction) * charsIn(place.index);
    for (let i = place.index + 1; i < endIndex; i++) {
      total += charsIn(i);
    }
    return total;
  }

  return {
    // A chapter (or PDF page) loaded: its characters of text.
    loaded(index, length) {
      chars.set(index, length);
    },
    get hasText() {
      return hasText();
    },
    // Where the reader is now: { index, fraction } (within the section). `reading` says
    // whether a reading action moved it; anything else (opening, a reflow, another device's
    // place) starts a new stretch from here.
    moved(place, reading, now = Date.now()) {
      const here = { index: place.index, fraction: place.fraction ?? 0 };
      const last = checkpoint;
      checkpoint = { ...here, time: now };
      if (!reading || !last || now - last.time > awayMs || !hasText()) {
        furthest = here;
        return;
      }
      const from = furthest && ahead(furthest, last) ? furthest : last;
      if (!ahead(here, from)) {
        return;
      }
      const text = between(from, here);
      furthest = here;
      // A far jump (a link, the next section after skipped ones) starts again from here.
      if (text === null || text <= 0) {
        return;
      }
      const spent = (now - last.time) / 60_000;
      if (spent <= 0 || text / spent > skimFactor * effective()) {
        return;
      }
      const weight = Math.min(minutes, memoryMinutes);
      charsPerMinute = (charsPerMinute * weight + text) / (weight + spent);
      minutes += spent;
      changed = true;
    },
    // A jump the reader made (Contents, the scrubber, Back): the next place starts a stretch.
    jumped() {
      checkpoint = null;
    },
    // The page hidden: time away isn't reading.
    paused() {
      checkpoint = null;
    },
    // Minutes left from a place to the end of section `endIndex - 1` (the chapter, or the book
    // with sizes.length).
    minutesLeft(place, endIndex) {
      return hasText() ? charsUntil(place, endIndex) / effective() : null;
    },
    // What goes with the next position write: the file's estimated text length (once a
    // chapter has loaded) and the speed (once something was measured since opening).
    report() {
      const r = ratio();
      const total = sizes.reduce((sum, size) => sum + size, 0);
      const textLength = r === null || !hasText() ? null : Math.max(1, Math.round(r * total));
      return {
        textLength,
        readingSpeed: changed ? { charsPerMinute: Math.min(20_000, Math.max(100, charsPerMinute)), minutes } : null,
      };
    },
  };
}
