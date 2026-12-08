// The reading fonts, all SIL OFL (each
// license in THIRD-PARTY-NOTICES.txt), bundled as latin and latin-ext woff2 files: the smaller of
// the variable and the regular / bold forms of each. A book only gets the @font-face
// rules of the font it's set in, and the browser fetches a file only once text uses it,
// so a font costs nothing until it's picked.

// Every file's built URL, by its path. Book documents load from blob: URLs, so the
// rules use absolute URLs.
const files = import.meta.glob(
  [
    '/node_modules/@fontsource-variable/source-serif-4/files/source-serif-4-latin{,-ext}-opsz-{normal,italic}.woff2',
    '/node_modules/@fontsource-variable/{eb-garamond,stix-two-text,source-sans-3}/files/*-latin{,-ext}-wght-{normal,italic}.woff2',
    '/node_modules/@fontsource/{literata,crimson-pro,libertinus-serif,atkinson-hyperlegible,inter,lexend,opendyslexic}/files/*-latin{,-ext}-{400,700}-{normal,italic}.woff2',
  ],
  { query: '?url', import: 'default', eager: true },
);

const ranges = {
  latin:
    'U+0000-00FF, U+0131, U+0152-0153, U+02BB-02BC, U+02C6, U+02DA, U+02DC, U+0304, U+0308, U+0329, U+2000-206F, U+20AC, U+2122, U+2191, U+2193, U+2212, U+2215, U+FEFF, U+FFFD',
  'latin-ext':
    'U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+0304, U+0308, U+0329, U+1D00-1DBF, U+1E00-1E9F, U+1EF2-1EFF, U+2020, U+20A0-20AB, U+20AD-20C4, U+2113, U+2C60-2C7F, U+A720-A7FF',
};

const serif = 'Georgia, serif';
const sans = 'system-ui, sans-serif';

// A font's files: `pattern` turns (subset, weight, style) into the file's path; a variable
// file covers `weights` (a range), a regular one its single weight.
function faces(pattern, { weights, variable }) {
  const list = [];
  for (const subset of ['latin', 'latin-ext']) {
    for (const style of ['normal', 'italic']) {
      for (const weight of variable ? [weights] : weights) {
        const url = files[pattern(subset, weight, style)];
        if (url) {
          list.push({ url, subset, style, weight });
        }
      }
    }
  }
  return list;
}

const variable = (pkg, name, axis, weights) =>
  faces((subset, _weight, style) => `/node_modules/@fontsource-variable/${pkg}/files/${name}-${subset}-${axis}-${style}.woff2`, {
    weights,
    variable: true,
  });
const regular = (pkg) =>
  faces((subset, weight, style) => `/node_modules/@fontsource/${pkg}/files/${pkg}-${subset}-${weight}-${style}.woff2`, {
    weights: [400, 700],
  });

// In the font picker's order and groups.
export const readingFonts = [
  { key: 'source-serif', name: 'Source Serif 4', group: 'Serif', fallback: serif, faces: variable('source-serif-4', 'source-serif-4', 'opsz', '200 900') },
  { key: 'literata', name: 'Literata', group: 'Serif', fallback: serif, faces: regular('literata') },
  { key: 'crimson-pro', name: 'Crimson Pro', group: 'Serif', fallback: serif, faces: regular('crimson-pro') },
  { key: 'eb-garamond', name: 'EB Garamond', group: 'Serif', fallback: serif, faces: variable('eb-garamond', 'eb-garamond', 'wght', '400 800') },
  { key: 'libertinus-serif', name: 'Libertinus Serif', group: 'Serif', fallback: serif, faces: regular('libertinus-serif') },
  { key: 'stix-two-text', name: 'STIX Two Text', group: 'Serif', fallback: serif, faces: variable('stix-two-text', 'stix-two-text', 'wght', '400 700') },
  { key: 'atkinson-hyperlegible', name: 'Atkinson Hyperlegible', group: 'Sans', fallback: sans, faces: regular('atkinson-hyperlegible') },
  { key: 'source-sans', name: 'Source Sans 3', group: 'Sans', fallback: sans, faces: variable('source-sans-3', 'source-sans-3', 'wght', '200 900') },
  { key: 'inter', name: 'Inter', group: 'Sans', fallback: sans, faces: regular('inter') },
  { key: 'lexend', name: 'Lexend', group: 'Dyslexia-friendly', fallback: sans, faces: regular('lexend') },
  { key: 'opendyslexic', name: 'OpenDyslexic', group: 'Dyslexia-friendly', fallback: sans, faces: regular('opendyslexic') },
  { key: 'book', name: 'The book’s own', group: null, fallback: null, faces: [] },
];

const byKey = new Map(readingFonts.map((font) => [font.key, font]));

export function readingFont(key) {
  return byKey.get(key) ?? byKey.get('source-serif');
}

// A font's file URLs (none for the book's own), to fetch them ahead (a download keeps the
// reading font for offline).
export function fontFiles(key) {
  const font = readingFont(key);
  return font.key === 'book' ? [] : font.faces.map((face) => new URL(face.url, location.href).href);
}

// The book's documents are blob: iframes, which the service worker doesn't answer for in
// every browser, so offline their font requests would fail. prepareFont fetches a font's
// files from the page (from the service worker's cache when offline) and fontCss then
// points at blob: copies, which work anywhere. Kept for the visit.
const prepared = new Map();

// Resolves true once the font's blob: copies are new (the book's CSS should be set again),
// false when there was nothing to do or a file couldn't be fetched (it keeps its URL).
export async function prepareFont(key) {
  const urls = fontFiles(key).filter((url) => !prepared.has(url));
  if (!urls.length) {
    return false;
  }
  const results = await Promise.all(
    urls.map(async (url) => {
      try {
        const response = await fetch(url);
        if (!response.ok) {
          return false;
        }
        prepared.set(url, URL.createObjectURL(await response.blob()));
        return true;
      } catch {
        return false;
      }
    }),
  );
  return results.some(Boolean);
}

// The @font-face rules and the font-family value for a font, or null for the book's own.
export function fontCss(key) {
  const font = readingFont(key);
  if (font.key === 'book') {
    return null;
  }
  // Its own family name, so a book declaring a font of the same name can't replace it.
  const family = `Armaria ${font.name}`;
  const rules = font.faces
    .map((face) => {
      const absolute = new URL(face.url, location.href).href;
      const url = prepared.get(absolute) ?? absolute;
      const format = String(face.weight).includes(' ') ? 'woff2-variations' : 'woff2';
      return `@font-face { font-family: "${family}"; font-style: ${face.style}; font-weight: ${face.weight}; font-display: block;
        src: url("${url}") format("${format}"); unicode-range: ${ranges[face.subset]}; }`;
    })
    .join('\n');
  return { rules, family: `"${family}", ${font.fallback}` };
}
