<script setup>
import { computed, nextTick, onBeforeUnmount, onMounted, provide, ref, shallowRef, watch } from 'vue';
import IconArrowLeft from '~icons/lucide/arrow-left';
import IconBookmark from '~icons/lucide/bookmark';
import IconContents from '~icons/lucide/table-of-contents';
import IconMore from '~icons/lucide/ellipsis-vertical';
import IconSearch from '~icons/lucide/search';
import IconServerOff from '~icons/lucide/server-off';
import IconUndo from '~icons/lucide/undo-2';
import IconWifiOff from '~icons/lucide/wifi-off';
import { getProgress, saveResources, setStatus } from '@/api/progress.js';
import { useLiveHints } from '@/composables/useLiveHints.js';
import { reportError } from '@/errorReports.js';
import { isComicFile } from '@/reader/bookFile.js';
import { createBookmarks } from '@/reader/bookmarks.js';
import { createBookSearch } from '@/reader/bookSearch.js';
import { createThumbnails } from '@/reader/comicThumbnails.js';
import { openFoliateBook } from '@/reader/foliateBook.js';
import { createProgressWriter } from '@/reader/progressWriter.js';
import { copyText, inRange, lookupText, screenPoint, screenRect, tintRange, watchTouchSelection, wordAt } from '@/reader/wordLookup.js';
import { createReadingClock, durationText, timeLeftText } from '@/reader/readingSpeed.js';
import { useDownloadsStore } from '@/stores/downloads.js';
import { useLiveStore } from '@/stores/live.js';
import { unreachable, useProgressQueueStore } from '@/stores/progressQueue.js';
import { useReadingSettingsStore } from '@/stores/readingSettings.js';
import { useThemeStore } from '@/stores/theme.js';
import BookmarkList from '@/ui/BookmarkList.vue';
import BottomSheet from '@/ui/BottomSheet.vue';
import Button from '@/ui/Button.vue';
import ContentsList from '@/ui/ContentsList.vue';
import EmptyState from '@/ui/EmptyState.vue';
import Icon from '@/ui/Icon.vue';
import IconButton from '@/ui/IconButton.vue';
import Menu from '@/ui/Menu.vue';
import MenuItem from '@/ui/MenuItem.vue';
import { online } from '@/ui/online.js';
import PanelTabs from '@/ui/PanelTabs.vue';
import Popover from '@/ui/Popover.vue';
import Scrubber from '@/ui/Scrubber.vue';
import SearchStrip from '@/ui/SearchStrip.vue';
import SelectionBar from '@/ui/SelectionBar.vue';
import SidePanel from '@/ui/SidePanel.vue';
import TextButton from '@/ui/TextButton.vue';
import { toast } from '@/ui/toast.js';
import BookSearch from './BookSearch.vue';
import ReadingSettings from './ReadingSettings.vue';
import WordLookup from './WordLookup.vue';

// An EPUB, MOBI, AZW3, PDF or comic (a CBZ, or an EPUB in a Comics library) open for
// reading: one screen over an engine adapter per
// format (foliate for books, reader/pdfBook.js for PDFs, reader/comicBook.js for comics, the
// same shape), so every format reads in the same app; only what the bars and settings offer
// changes with the format. A comic has no text: no Search, dictionary or time left; its
// scrubber shows page pictures, and its reading direction is the book's, else its series
// edition's, else left to right. Only the book is on screen; a top bar (Back, the title, Contents, Aa for the reading settings) and
// a bottom bar (the chapter and time left in it, the scrubber, the print page, the
// percentage and time left in the book) show on demand over the page, never moving the
// text:
//   touch / click   left third back, right third forward (swapped for right-to-left
//                   books), middle shows or hides the bars; with the bars showing, a
//                   tap on the page only hides them. Scrolling layout: a tap anywhere
//                   shows or hides them
//   mouse           pointing at the top or bottom edge shows them; they hide after a
//                   few seconds without movement unless the pointer is over them
//   keys            ← → (swapped for RTL), Page Up / Down, Space / Shift+Space turn;
//                   Escape and Enter show and hide the bars
//   wheel           one gesture, one page
// The scrolling layout scrolls one chapter at a time (foliate's); the wheel, a swipe and
// ↓ / ↑ scroll, and the turn keys scroll a screen. Scrolling on past a chapter's end (or
// above its top) moves to the next chapter (or the previous one), but only a new gesture
// or a fresh key press that begins at the edge: a held key or the scroll that got there
// stops there.
// The look is this device's reading settings (stores/readingSettings.js), changed live from
// a sheet (phones) or a popover under Aa (wide screens): the reading theme colors the whole
// screen (bars, panels, the title bar) and the warm tint goes over all of it.
// Contents (a side panel; full screen on phones) and the scrubber jump through the book;
// after either, "Back to 34%" returns to where you were until you read on. Search (the same
// side panel, components/reader/BookSearch.vue; Ctrl / ⌘ + F) lists the matches; while a
// search has results a search strip takes the quiet status's place (in the bottom bar while
// the bars show): ‹ 3 of 42 › (Ctrl / ⌘ + G, F3, with Shift back), the query (the results
// again) and × (ends the search); before a result is chosen it shows "42 results" and ‹ ›
// step from where you're reading. Bookmark (Ctrl / ⌘ + D) adds one at the start of what's on
// screen, or removes the ones in view; while one is in view the button is filled and a small
// mark sits before the percentage in the quiet status. They're listed in the Contents
// panel's Bookmarks tab (reader/bookmarks.js; the panel is only Bookmarks for a book
// without contents). For room for the title, under 30rem Search and Bookmark fold into a ⋮
// menu, and under 21rem Contents too. The dictionary (WordNet on the server; WordLookup.vue):
// on touch, a selection brings the selection bar, docked at the bottom in the status's place
// (the system's own menu over a selection, which a page can't hide or add to, never goes
// there): Look up (up to 3 words), Search and Copy, each clearing the selection so that
// menu goes too; Look up tints the word while its definition shows (a sheet on phones, a
// popover by the word from 48rem). A mouse's selection opens nothing (people select to keep
// their place), and a right-click (or the menu key) opens our menu instead of the browser's:
// Look up, Search and Copy. A tap on the page, Escape or turning the page closes the
// definition. Right-to-left books
// and comics run the scrubber and the quiet status's bar from the right. Time left comes
// from the reading clock (reader/readingSpeed.js), which measures the reader's speed as
// they read and goes to the server with the position.
// Paging past the last page marks the book finished. Progress follows the write rules
// (reader/progressWriter.js): it opens at the server's place, writes only reading, and
// checks the server again when it comes back into view or another device reads it.
const props = defineProps({
  bookId: { type: Number, required: true },
  title: { type: String, required: true },
  editionId: { type: Number, required: true },
  // { id, format }
  file: { type: Object, required: true },
  // The file's bytes: a File (books), reader/bookFile.js' pdfFile() (PDFs) or comicFile()
  // (comics: the page list).
  source: { type: Object, required: true },
  // The server's progress when the reader was opened (api/progress.js).
  progress: { type: Object, required: true },
});
// gone (the server's error): the open book or file isn't there any more (the server refused
// a part of a PDF, or a place save as not found).
const emit = defineEmits(['close', 'gone']);

const root = ref(null);
const stage = ref(null);
const ready = ref(false);
const failed = ref(null);
// A PDF's page (or its opening) is held up by a part of the file that won't arrive.
const waiting = ref(false);
// How the wait is worded. Offline says so at once; back online it says so a little longer,
// since the page is asked for again that instant and usually draws before "Can’t reach the
// Armaria server" could be read.
const waitingOffline = ref(!online.value);
let backOnline = null;
watch(online, (now) => {
  clearTimeout(backOnline);
  if (now) {
    backOnline = setTimeout(() => (waitingOffline.value = false), 2000);
  } else {
    waitingOffline.value = true;
  }
});
onBeforeUnmount(() => clearTimeout(backOnline));
const controls = ref(false);
const chapter = ref(null);
const fraction = ref(null);
// Where the reader is in the section ({ index, fraction }), the contents entry it's in and
// the print page (books with a page list).
const place = ref(null);
const tocId = ref(null);
const page = ref(null);
// From the book once open: its contents, the print pages' total, the scrubber's ticks.
const contents = ref([]);
const hasPages = ref(false);
const lastPage = ref(null);
const ticks = ref([]);
// Minutes left in the chapter and the book.
const minutesLeft = ref({ chapter: null, book: null });
const sideMargin = ref(1.375);
const status = ref(props.progress.status);

const percentOf = (total) => `${Math.floor(total * 100)}%`;
const percent = computed(() => (fraction.value === null ? null : percentOf(fraction.value)));
const pageText = computed(() => (page.value ? (lastPage.value ? `p. ${page.value} of ${lastPage.value}` : `p. ${page.value}`) : null));
const chapterLeft = computed(() => timeLeftText(minutesLeft.value.chapter, 'chapter'));
const bookLine = computed(() => {
  const left = minutesLeft.value.book === null ? null : `${durationText(minutesLeft.value.book)} left in book`;
  return [percent.value, left].filter(Boolean).join(' · ');
});

let engine = null;
let clock = null;
const queue = useProgressQueueStore();
// While this reader is open it keeps the download's copy of the place itself (above), so
// the downloads store leaves this book's progress hints alone.
const downloads = useDownloadsStore();
const live = useLiveStore();
downloads.reading(props.bookId);
const writer = createProgressWriter({
  bookId: props.bookId,
  editionId: props.editionId,
  fileId: props.file.id,
  // The server's word also goes into a downloaded book's copy of the place, unless a newer
  // place is already waiting to be sent (the copy has that one).
  onSaved: (progress) => {
    status.value = progress.status;
    if (!writer.waiting) {
      downloads.rememberProgress(props.bookId, progress);
    }
  },
  // Each place as it leaves: a downloaded book's copy takes it at once, so the book opens
  // there with no connection even if the answer never comes back.
  onSent: (place, at) => queue.keep(props.bookId, props.editionId, place, at, { fraction: fraction.value }),
  // The server no longer has this book, edition or file (its library was removed, say).
  onGone: (error) => !closed && emit('gone', error),
  // Not sent (offline): it waits in the progress queue, which also moves a download's place.
  onUnsent: (place, at) => queue.position(props.bookId, props.editionId, place, at, { fraction: fraction.value }),
  extra: () => clock?.report() ?? {},
});

// Colors and layout ---------------------------------------------------------------

const theme = useThemeStore();
const reading = useReadingSettingsStore();
reading.load();
const settings = computed(() => reading.settings);
const isPdf = props.file.format === 'pdf';
const isComic = isComicFile(props.file);
const canSearch = !isComic;
// A comic's own reading direction: the book's, else its series
// edition's (the page list has whichever is set): 'ltr', 'rtl' or 'vertical' (a webtoon,
// always scrolled); null when neither says, and then the device's comic direction and layout
// apply.
const comicOwnDirection = isComic ? (props.source.dir ?? null) : null;
const comicLayout = computed(() => (comicOwnDirection === 'vertical' ? 'scroll' : (settings.value.comicLayout ?? 'pages')));
// Scrolling, a comic reads top to bottom: no direction for keys, taps or the scrubber.
const comicDirection = computed(() => {
  if (comicLayout.value === 'scroll') {
    return 'ltr';
  }
  return comicOwnDirection === 'ltr' || comicOwnDirection === 'rtl' ? comicOwnDirection : (settings.value.comicDirection ?? 'ltr');
});
// The settings in effect for this format: a PDF and a comic each have their own layout, and
// a comic its direction.
const effective = computed(() => {
  if (isPdf) {
    return { ...settings.value, layout: settings.value.pdfLayout };
  }
  return isComic ? { ...settings.value, layout: comicLayout.value, direction: comicDirection.value } : settings.value;
});
const scrolled = computed(() => effective.value.layout === 'scroll');

// The PDF's zoom (the settings' Zoom row shows and changes it; never saved).
const zoom = ref(1);
const zoomSteps = ref([1]);
// Whether two pages show side by side now (a comic's Shift by one only shows then).
const twoPages = ref(false);
provide('readerView', {
  format: isPdf ? 'pdf' : isComic ? 'comic' : 'book',
  zoom,
  zoomSteps,
  twoPages,
  // A comic's own direction, 'ltr' | 'rtl' | 'vertical' (its row in the settings is then
  // disabled; vertical, its layout's), or null.
  comicDirection: comicOwnDirection,
  setZoom: (value) => engine?.zoom?.set(value),
});

// The reading theme; until one is picked, the app's light or dark.
const readingTheme = computed(() => settings.value.theme ?? (theme.isDark ? 'dark' : 'light'));
const darkPage = computed(() => readingTheme.value === 'dark' || readingTheme.value === 'black');

// A token's color as #rrggbb (the title bar's theme-color takes plain colors only).
function hexOf(color) {
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 1;
  const context = canvas.getContext('2d');
  context.fillStyle = color;
  context.fillRect(0, 0, 1, 1);
  const [r, g, b] = context.getImageData(0, 0, 1, 1).data;
  return `#${[r, g, b].map((n) => n.toString(16).padStart(2, '0')).join('')}`;
}

// The book's colors come from the reader's own tokens (the reading theme's, on <body>),
// so the page matches the bars.
function look() {
  const style = getComputedStyle(root.value);
  const token = (name) => style.getPropertyValue(`--color-${name}`).trim();
  return {
    colors: { page: token('surface'), ink: token('on-surface'), link: token('accent'), scheme: darkPage.value ? 'dark' : 'light' },
    settings: effective.value,
    theme: readingTheme.value,
  };
}

function applyStyles() {
  if (!root.value) {
    return;
  }
  const current = look();
  engine?.setLook(current);
  theme.setBarColor(hexOf(current.colors.page));
}

function applyLayout() {
  if (!root.value) {
    return;
  }
  const layout = engine?.setLayout(root.value.clientWidth, effective.value);
  if (layout) {
    sideMargin.value = layout.sideRem;
  }
  if (engine?.zoom) {
    zoomSteps.value = engine.zoom.steps;
  }
  twoPages.value = Boolean(engine?.twoUp);
  if (isComic && engine) {
    rtl.value = engine.dir === 'rtl';
  }
}

watch(readingTheme, (name) => theme.setReadingTheme(name), { immediate: true });

// A change of theme or setting shows on the page at once (foliate keeps the place).
watch([readingTheme, settings], () =>
  nextTick(() => {
    applyStyles();
    applyLayout();
  }),
);

// The warm tint over the whole screen: up to about a third of the tint color, multiplied.
const tintOpacity = computed(() => (settings.value.tint / 100) * 0.35);

// The reading status while reading: each part is a setting.
const showStatus = computed(() => settings.value.showTime || settings.value.showPercent || settings.value.showBar);
// A book's pages keep the status in their bottom margin. Scrolling, the text would run under
// it (foliate's margins there are only padding at a chapter's start and end), and a PDF's
// page can always run under it (zoomed in, or scrolling), so the book's area stops above
// it: room for the line and the bar, or the bar alone.
const statusRoom = computed(() => {
  if (!scrolled.value && !isPdf && !isComic) {
    return null;
  }
  // The search strip takes the status's place: a touch-sized row. (The selection bar sits
  // over this room without changing it: the text moving would lose the selection.)
  if (searchStrip.value) {
    return '2.75rem';
  }
  if (!showStatus.value) {
    return null;
  }
  return settings.value.showTime || settings.value.showPercent ? '3rem' : '1.75rem';
});

// Reading settings: a sheet on phones, a popover under Aa from 48rem.
const settingsOpen = ref(false);
// The dictionary's definition (WordLookup.vue), by the word or in a sheet.
const lookupOpen = ref(false);
const lookupPanel = ref(null);

// Text selected by touch ({ doc, text }), while it's selected: the selection bar docks at
// the bottom (the system's own menu over the selection, which a page can neither hide nor
// add to, never goes there). Each of its actions clears the selection, so that menu goes
// too; Look up tints the word instead while its definition shows.
const selected = shallowRef(null);
let clearTint = () => {};
watch(lookupOpen, (open) => {
  if (!open) {
    clearTint();
    clearTint = () => {};
  }
});

// The selection's text and range, then the selection cleared.
function takeSelection() {
  const doc = selected.value?.doc;
  const selection = doc?.getSelection();
  selected.value = null;
  if (!selection || selection.isCollapsed) {
    return null;
  }
  const taken = { doc, text: selection.toString(), range: selection.getRangeAt(0).cloneRange() };
  selection.removeAllRanges();
  return taken;
}

function lookUpSelection() {
  const taken = takeSelection();
  if (!taken) {
    return;
  }
  clearTint();
  // A book's engine draws it like its search tints; a PDF's text layer gets a highlight.
  clearTint = engine?.markWord ? engine.markWord(taken.range) : tintRange(taken.range);
  lookupPanel.value?.lookUp(taken.text, screenRect(taken.range, taken.doc));
}

function searchSelection() {
  const taken = takeSelection();
  if (taken) {
    searchFor(taken.text);
  }
}

async function copySelection() {
  const taken = takeSelection();
  if (taken) {
    await copyText(taken.text);
    toast('Copied');
  }
}
// Whether they were open when the latest press began, in this page or in the book's: the
// sheet or popover can close itself before the tap's click arrives here (a press in the
// margins, or the focus moving into the book's frame), and that tap must still only close
// it. Read first, in the capture phase, before they react.
let openAtPress = false;
function onPress() {
  openAtPress = settingsOpen.value || lookupOpen.value;
}
const wideQuery = matchMedia('(width >= 48rem)');
const wide = ref(wideQuery.matches);
const onWideChange = (e) => (wide.value = e.matches);
wideQuery.addEventListener('change', onWideChange);

let resizeObserver = null;

// Controls ------------------------------------------------------------------------

let hideTimer = 0;
let overBars = false;

function showControls({ autoHide = false } = {}) {
  controls.value = true;
  clearTimeout(hideTimer);
  if (autoHide) {
    hideTimer = setTimeout(() => {
      const focused = root.value?.querySelector('[data-bars]')?.contains(document.activeElement);
      if (!overBars && !focused && !settingsOpen.value) {
        controls.value = false;
      }
    }, 3000);
  }
}

// The settings belong to the bars: whatever hides the bars closes them too.
function hideControls() {
  clearTimeout(hideTimer);
  controls.value = false;
  settingsOpen.value = false;
}

// Jumps -----------------------------------------------------------------------------

// Contents: a side panel (full screen on phones).
const contentsOpen = ref(false);

// Search: the panel, and the strip while a search has results (so the tints on the page are
// always explained, and × ends it).
const search = createBookSearch(() => engine);
const searchOpen = ref(false);
const searchPanel = ref(null);
// Opened by Ctrl / ⌘ + F: the field takes the focus even with results showing.
const searchFieldFirst = ref(false);
// Opened for selected text: the results, never the field (no keyboard over them).
const searchListFirst = ref(false);
const searchStrip = computed(() => search.results.value.length > 0);
// Before a result is chosen, ‹ › step from where you're reading (the engine's
// resultFromHere): onward to the first result on this page or after it, back to the last
// before it. While the search still runs, onward may be a result not found yet.
function resultFromHere(dir) {
  const refs = search.results.value.map((result) => result.ref);
  return engine?.resultFromHere ? engine.resultFromHere(refs, dir) : -1;
}
const canPrev = computed(() => {
  if (search.current.value >= 0) {
    return search.current.value > 0;
  }
  // Moving changes the answer.
  void place.value;
  return resultFromHere(-1) >= 0;
});
const canNext = computed(() => {
  if (search.current.value >= 0) {
    return search.current.value < search.results.value.length - 1;
  }
  void place.value;
  return search.running.value || resultFromHere(1) >= 0;
});

// Bookmarks: the button and the status mark show while one is in view; the Contents
// panel's Bookmarks tab lists them. The panel opens on the tab last used (Contents first);
// a book without contents has only Bookmarks.
const bookmarks = createBookmarks({ bookId: props.bookId, fileId: props.file.id, getEngine: () => engine });
const bookmarked = computed(() => bookmarks.here.value.length > 0);
const bookmarkLabel = computed(() => (bookmarked.value ? 'Remove bookmark' : 'Add bookmark'));
const contentsTab = ref('contents');
const editingBookmarks = ref(false);
const panelTabs = [
  { value: 'contents', label: 'Contents' },
  { value: 'bookmarks', label: 'Bookmarks' },
];
const contentsLabel = computed(() => (contents.value.length ? 'Contents' : 'Bookmarks'));
const showingContents = computed(() => contents.value.length > 0 && contentsTab.value === 'contents');
watch(contentsOpen, (open) => {
  editingBookmarks.value = false;
  if (open) {
    bookmarks.load();
  }
});
watch(contentsTab, () => (editingBookmarks.value = false));

// A bookmark from the list: the panel closes and the bars hide, as after Contents.
function chooseBookmark(entry) {
  contentsOpen.value = false;
  jump(() => engine.goToPosition(entry.bookmark), { hide: true });
}

// Narrow screens: under 30rem Search and Bookmark fold into a
// ⋮ menu, under 21rem Contents too. The reader's own width, not the window's.
const readerWidth = ref(0);
const remPx = () => parseFloat(getComputedStyle(document.documentElement).fontSize);
const foldTools = computed(() => readerWidth.value > 0 && readerWidth.value < 30 * remPx());
const foldContents = computed(() => readerWidth.value > 0 && readerWidth.value < 21 * remPx());

// Where the reader was before a Contents or scrubber jump, until they read on from the
// new place: { position, label }. A second jump keeps the first place. A jump that lands
// where the reader already was (a bookmark on the page showing) offers no Back.
const jumpedFrom = ref(null);
// The next move is a jump's landing, not reading on.
let landing = false;

const samePlace = (a, b) =>
  Boolean(a && b) && a.resourceIndex === b.resourceIndex && a.progression === b.progression && (a.anchor ?? null) === (b.anchor ?? null);

async function jump(go, { hide }) {
  const before = engine.position();
  const marked = !jumpedFrom.value && before;
  if (marked) {
    jumpedFrom.value = { position: before, label: page.value ? `p. ${page.value}` : percent.value };
  }
  clock.jumped();
  landing = true;
  if (hide) {
    hideControls();
  }
  try {
    await go();
  } finally {
    landing = false;
    if (marked && samePlace(jumpedFrom.value?.position, before) && samePlace(before, engine.position())) {
      jumpedFrom.value = null;
    }
  }
}

// A Contents entry: the panel closes and the bars hide, as after a page turn.
function chooseEntry(entry) {
  contentsOpen.value = false;
  jump(() => engine.goToHref(entry.href), { hide: true });
}

// The scrubber: the bars stay up (you're likely adjusting).
function scrubTo(total) {
  jump(() => engine.goToFraction(total), { hide: false });
}

// A search result from the panel: the panel closes and the bars hide, as after Contents.
function chooseResult(result) {
  searchOpen.value = false;
  const index = search.results.value.findIndex((r) => r.id === result.id);
  showResult(index, { hide: true });
}

function showResult(index, { hide }) {
  const result = search.results.value[index];
  if (!result || !ready.value) {
    return;
  }
  search.current.value = index;
  jump(() => engine.goToResult(result.ref), { hide });
}

// ‹ › on the strip, Ctrl / ⌘ + G: the next or previous result; before one is chosen, the
// nearest from where you're reading. Onward while the search still runs and none is found
// after here yet, it goes to the first that turns up (or nowhere, if none does). The bars
// stay as they are.
let waitingStop = null;
function stopWaiting() {
  waitingStop?.();
  waitingStop = null;
}
function stepResult(dir) {
  stopWaiting();
  const count = search.results.value.length;
  if (!count) {
    return;
  }
  const at = search.current.value;
  const next = at < 0 ? resultFromHere(dir) : at + dir;
  if (next >= 0 && next < count) {
    showResult(next, { hide: false });
  } else if (at < 0 && dir > 0 && search.running.value) {
    const query = search.searched.value;
    waitingStop = watch([search.results, search.running], () => {
      if (search.searched.value !== query || search.current.value >= 0) {
        stopWaiting();
        return;
      }
      const found = resultFromHere(1);
      if (found >= 0) {
        stopWaiting();
        showResult(found, { hide: false });
      } else if (!search.running.value) {
        stopWaiting();
      }
    });
  }
}

// The search panel; Ctrl / ⌘ + F puts the focus in its field (an active search's text
// selected), even with results showing.
function openSearch({ field = false } = {}) {
  settingsOpen.value = false;
  contentsOpen.value = false;
  searchListFirst.value = false;
  if (searchOpen.value) {
    searchPanel.value?.focusField();
    return;
  }
  searchFieldFirst.value = field;
  searchOpen.value = true;
}

// Search for selected text (the selection bar, the right-click menu): the panel opens on the
// results as they arrive, not the field, so no keyboard comes up over them.
function searchFor(text) {
  const query = text.trim().split(/\s+/).join(' ');
  if (!canSearch || !query) {
    return;
  }
  settingsOpen.value = false;
  contentsOpen.value = false;
  lookupOpen.value = false;
  search.query.value = query;
  search.run(query);
  searchFieldFirst.value = false;
  searchListFirst.value = true;
  searchOpen.value = true;
}

async function goBack() {
  const back = jumpedFrom.value;
  if (!back) {
    return;
  }
  jumpedFrom.value = null;
  clock.jumped();
  landing = true;
  try {
    await engine.goToPosition(back.position);
  } finally {
    landing = false;
  }
}

// A comic's page pictures for the scrubber.
const thumbnails = isComic ? createThumbnails(() => engine) : null;

// The scrubber's label while dragging: the chapter, the percentage, the print page; for a
// comic the page, the percentage and the page's picture.
function scrubPreview(total) {
  if (thumbnails && engine) {
    const { index } = engine.placeAt(total);
    const { width, height } = engine.pageSize(index);
    return {
      title: `p. ${index + 1} of ${lastPage.value}`,
      detail: percentOf((index + 1) / engine.sizes.length),
      image: { src: thumbnails.want(index), width, height },
    };
  }
  const where = engine?.entryAt(total)?.label ?? chapter.value ?? '';
  const pageAt = hasPages.value ? engine.pageAt(total) : null;
  return { title: where, detail: [percentOf(total), pageAt ? `p. ${pageAt}` : null].filter(Boolean).join(' · ') };
}

const scrubText = (total) =>
  [percentOf(total), engine?.entryAt(total)?.label ?? (isComic && engine ? `page ${engine.pageAt(total)} of ${lastPage.value}` : null)].filter(Boolean).join(', ');

// The page a contents entry starts on, when the engine can tell.
const entryPage = (entry) => engine?.pageOfEntry(entry) ?? null;

// A link in the book (to a footnote, "see page 42") is about to be followed: like a jump,
// "Back to ..." returns to where the reader was.
function followingLink() {
  if (!jumpedFrom.value && engine?.position()) {
    jumpedFrom.value = { position: engine.position(), label: page.value ? `p. ${page.value}` : percent.value };
  }
  clock?.jumped();
  landing = true;
}

// Time left: to the next section a contents entry starts (the chapter), and to the end.
function updateTimeLeft() {
  if (!clock || !place.value) {
    return;
  }
  const next = contents.value.find((entry) => entry.index !== null && entry.index > place.value.index);
  const end = engine.sizes.length;
  minutesLeft.value = {
    // Without contents there are no chapters, only the book.
    chapter: contents.value.length ? clock.minutesLeft(place.value, next?.index ?? end) : null,
    book: clock.minutesLeft(place.value, end),
  };
}

function toggleControls(options) {
  if (controls.value) {
    hideControls();
  } else {
    showControls(options);
  }
}

// Page turns ----------------------------------------------------------------------

// Right-to-left books (page-progression-direction) and comics turn forward to the left.
const rtl = ref(false);

let finishing = false;

async function forward() {
  hideControls();
  if (engine.atEnd) {
    await finish();
  } else {
    await engine.next();
  }
}

async function back() {
  hideControls();
  await engine.prev();
}

const left = () => (rtl.value ? forward() : back());
const right = () => (rtl.value ? back() : forward());

// Paging past the last page: the last place goes first, then the book is finished. The
// bars come up, so Back is right there.
async function finish() {
  showControls();
  if (finishing || status.value === 'finished') {
    return;
  }
  finishing = true;
  try {
    await writer.settle();
    let progress;
    try {
      progress = await setStatus(props.bookId, 'finished');
    } catch (error) {
      // Offline or the server down: it waits in the progress queue.
      if (!unreachable(error)) {
        throw error;
      }
      await queue.setStatus(props.bookId, 'finished');
      progress = { status: 'finished' };
    }
    status.value = progress.status;
    toast('Marked as finished');
  } catch {
    // Refused: paging past the end again tries again.
  } finally {
    finishing = false;
  }
}

// Input ---------------------------------------------------------------------------

// Where an event happened, in the reader's own coordinates. Events from inside the book
// (its documents are iframes) are moved out by the iframe's position.
function readerPoint(event, doc) {
  const frame = doc?.defaultView?.frameElement?.getBoundingClientRect() ?? { left: 0, top: 0 };
  const box = root.value.getBoundingClientRect();
  return { x: frame.left + event.clientX - box.left, y: frame.top + event.clientY - box.top, width: box.width, height: box.height };
}

function onClick(event, doc) {
  // Links are foliate's to follow (a jump, so it writes); a selection is for the
  // dictionary, never a turn.
  if (event.defaultPrevented || !ready.value || !(doc ?? document).getSelection()?.isCollapsed || event.target?.closest?.('a[href]')) {
    return;
  }
  // With the settings or a definition open, a tap on the page closes just them (the bars
  // stay as they are; the next tap shows or hides those). It may have closed itself already
  // (see openAtPress); otherwise it's closed here.
  const closing = settingsOpen.value || lookupOpen.value || openAtPress;
  openAtPress = false;
  if (closing) {
    settingsOpen.value = false;
    lookupOpen.value = false;
    return;
  }
  if (controls.value) {
    hideControls();
    return;
  }
  const { x, width } = readerPoint(event, doc);
  const mouse = event.pointerType === 'mouse';
  if (scrolled.value) {
    showControls({ autoHide: mouse });
  } else if (x < width / 3) {
    left();
  } else if (x > (width * 2) / 3) {
    right();
  } else {
    showControls({ autoHide: mouse });
  }
}

// A PDF: a double tap or click zooms to 2× at that spot, and again back to fit; in the
// middle third when turning pages (the sides turn), anywhere when scrolling. The two taps
// show and hide the bars, which leaves them as they were.
function onDoubleClick(event) {
  if (!ready.value || !engine?.zoom) {
    return;
  }
  const { x, width } = readerPoint(event, null);
  if (!scrolled.value && (x < width / 3 || x > (width * 2) / 3)) {
    return;
  }
  document.getSelection()?.removeAllRanges();
  engine.zoom.toggle([event.clientX, event.clientY]);
}

function onPointerMove(event, doc) {
  if (event.pointerType !== 'mouse' || !ready.value) {
    return;
  }
  const { y, height } = readerPoint(event, doc);
  const edge = 4 * parseFloat(getComputedStyle(document.documentElement).fontSize);
  if (y < edge || y > height - edge || controls.value) {
    showControls({ autoHide: true });
  }
}

function onKey(event) {
  // Search: Ctrl / ⌘ + F opens it (the browser's own find sees only the loaded chapter or the
  // drawn PDF pages); Ctrl / ⌘ + G and F3 step through the results (Shift: back).
  const command = (event.ctrlKey || event.metaKey) && !event.altKey;
  const key = event.key.length === 1 ? event.key.toLowerCase() : event.key;
  if (ready.value && command && key === 'f') {
    event.preventDefault();
    if (canSearch) {
      openSearch({ field: true });
    }
    return;
  }
  // Bookmark: Ctrl / ⌘ + D (instead of the browser bookmarking the page), not in a panel.
  if (ready.value && command && key === 'd') {
    event.preventDefault();
    if (!event.target?.closest?.('[role=dialog]')) {
      bookmarks.toggle();
    }
    return;
  }
  if (ready.value && ((command && key === 'g') || key === 'F3')) {
    event.preventDefault();
    if (!event.target?.closest?.('[role=dialog]')) {
      stepResult(event.shiftKey ? -1 : 1);
    }
    return;
  }
  // With the settings open, keys are theirs (arrows move through a choice; Escape closes
  // them, which the panel does itself unless the key was pressed in the book).
  // Keys in a panel, popover, sheet or menu are theirs (Escape closes them).
  const inPanel = Boolean(event.target?.closest?.('[role=dialog], [role=menu]'));
  // A definition open: Escape in the book closes it (in it, it closes itself).
  if (lookupOpen.value && event.key === 'Escape' && !inPanel) {
    lookupOpen.value = false;
    event.preventDefault();
    return;
  }
  if (settingsOpen.value) {
    if (event.key === 'Escape' && !inPanel) {
      settingsOpen.value = false;
      event.preventDefault();
    }
    return;
  }
  // A PDF's zoom: Ctrl / ⌘ + and − step it, Ctrl / ⌘ 0 goes back to fit (instead of the
  // browser zooming the whole app).
  if (ready.value && engine?.zoom && (event.ctrlKey || event.metaKey) && !event.altKey && !inPanel) {
    const zoomKeys = { '+': 1, '=': 1, '-': -1, _: -1, 0: 0 };
    if (event.key in zoomKeys) {
      event.preventDefault();
      if (zoomKeys[event.key] === 0) {
        engine.zoom.reset();
      } else {
        engine.zoom.step(zoomKeys[event.key]);
      }
      return;
    }
  }
  if (!ready.value || inPanel || event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey) {
    return;
  }
  const onControl = event.target?.closest?.('button, a[href], input, select, textarea');
  // Scrolling: ↓ / ↑ scroll as usual. At a chapter's end (or top), a key that would go on
  // moves to the next chapter (or the previous one) only on a fresh press: a held key
  // scrolls to the edge and stops there.
  if (scrolled.value) {
    const dir = scrollKeyDirection(event, onControl);
    if (dir && (dir > 0 ? engine.atSectionEnd : engine.atSectionStart)) {
      event.preventDefault();
      if (!event.repeat) {
        (dir > 0 ? forward : back)();
      }
      return;
    }
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      return;
    }
  }
  const turns = {
    ArrowLeft: left,
    ArrowRight: right,
    PageDown: forward,
    PageUp: back,
  };
  let handled = true;
  if (turns[event.key]) {
    turns[event.key]();
  } else if (event.key === ' ' && !onControl) {
    (event.shiftKey ? back : forward)();
  } else if (event.key === 'Escape' || (event.key === 'Enter' && !onControl)) {
    toggleControls();
  } else {
    handled = false;
  }
  if (handled) {
    event.preventDefault();
  }
}

// Which way a key moves through the book when scrolling (1 on, -1 back, 0 neither).
function scrollKeyDirection(event, onControl) {
  switch (event.key) {
    case 'ArrowDown':
    case 'PageDown':
      return 1;
    case 'ArrowUp':
    case 'PageUp':
      return -1;
    case 'ArrowRight':
      return rtl.value ? -1 : 1;
    case 'ArrowLeft':
      return rtl.value ? 1 : -1;
    case ' ':
      return onControl ? 0 : event.shiftKey ? -1 : 1;
    default:
      return 0;
  }
}

// Wheel and touch input over a panel, popover, sheet or menu is theirs (scrolling a
// definition), never a turn.
const overPanel = (event) => Boolean(event.target?.closest?.('[role=dialog], [role=menu]'));

// A trackpad sends a stream of wheel events for one swipe: the first turns the page and
// the rest are ignored until they stop.
let wheelLocked = false;
let wheelTimer = 0;
function onWheel(event) {
  // Ctrl / ⌘ + wheel is a PDF's zoom (the engine's); zoomed in, the wheel moves around the
  // page instead of turning it.
  if (!ready.value || settingsOpen.value || contentsOpen.value || searchOpen.value || overPanel(event) || event.ctrlKey || event.metaKey) {
    return;
  }
  if (engine?.zoomed) {
    return;
  }
  if (scrolled.value) {
    onScrollingWheel(event);
    return;
  }
  const sideways = Math.abs(event.deltaX) > Math.abs(event.deltaY);
  const delta = sideways ? event.deltaX : event.deltaY;
  if (delta !== 0 && !wheelLocked) {
    wheelLocked = true;
    if (sideways) {
      (delta > 0 ? right : left)();
    } else {
      (delta > 0 ? forward : back)();
    }
  }
  clearTimeout(wheelTimer);
  wheelTimer = setTimeout(() => (wheelLocked = false), 250);
}

// Scrolling: the wheel scrolls as usual, and scrolling on past a chapter's end (or above
// its top) moves to the next chapter (or the previous one). Only a new wheel gesture that
// begins at the edge counts (the one that scrolled there stops there), once it has pushed
// about a mouse notch further; one gesture moves at most one chapter. A gesture is the
// stream of wheel events with no gap of 250 ms.
const pullDistance = 100;
let wheelPull = null;
let wheelPullTimer = 0;
function onScrollingWheel(event) {
  const dy = event.deltaMode === 1 ? event.deltaY * 16 : event.deltaY;
  if (!dy) {
    return;
  }
  const dir = Math.sign(dy);
  wheelPull ??= { dir, atEdge: dir > 0 ? engine.atSectionEnd : engine.atSectionStart, distance: 0, done: false };
  clearTimeout(wheelPullTimer);
  wheelPullTimer = setTimeout(() => (wheelPull = null), 250);
  if (wheelPull.done || !wheelPull.atEdge || wheelPull.dir !== dir) {
    return;
  }
  wheelPull.distance += Math.abs(dy);
  if (wheelPull.distance >= pullDistance) {
    wheelPull.done = true;
    (dir > 0 ? forward : back)();
  }
}

// foliate turns pages on a swipe itself; a swipe onward from the last page is paging
// past the end. Scrolling: a new swipe that begins at a chapter's end (or top) and pulls
// on by 3rem moves to the next chapter (or the previous one); the swipe that scrolled
// there stops there.
// A PDF turns on a swipe here (foliate does its own), unless it's zoomed in (a swipe moves
// around the page) or two fingers are pinching.
let touchStart = null;
function onTouchStart(event) {
  const touch = event.changedTouches[0];
  if (event.touches.length > 1 || overPanel(event)) {
    touchStart = null;
    return;
  }
  touchStart = {
    x: touch?.screenX ?? 0,
    y: touch?.screenY ?? 0,
    atEnd: engine?.atEnd ?? false,
    atSectionStart: engine?.atSectionStart ?? false,
    atSectionEnd: engine?.atSectionEnd ?? false,
  };
}
function onTouchEnd(event) {
  if (!touchStart || !ready.value || contentsOpen.value || searchOpen.value) {
    return;
  }
  const touch = event.changedTouches[0];
  const far = 3 * parseFloat(getComputedStyle(document.documentElement).fontSize);
  if (scrolled.value) {
    // Positive: the finger moved up, scrolling on.
    const dy = touchStart.y - (touch?.screenY ?? 0);
    if (dy > far && touchStart.atSectionEnd) {
      forward();
    } else if (-dy > far && touchStart.atSectionStart) {
      back();
    }
  } else {
    const dx = (touch?.screenX ?? 0) - touchStart.x;
    const dy = (touch?.screenY ?? 0) - touchStart.y;
    const onward = rtl.value ? dx > 0 : dx < 0;
    const sideways = Math.abs(dx) > far && Math.abs(dx) > 1.5 * Math.abs(dy);
    if (touchStart.atEnd && onward && sideways) {
      finish();
    } else if (sideways && !engine.swipes && !engine.zoomed) {
      (onward ? forward : back)();
    }
  }
  touchStart = null;
}

// Each chapter document of the book is its own iframe (events there don't reach this
// page), so each gets the same listeners as the page itself.
// Returns a function that removes them again (the page's own; a chapter's go with it).
function listen(target, doc) {
  const handlers = [
    ['pointermove', (e) => onPointerMove(e, doc)],
    ['keydown', onKey],
    ['wheel', onWheel, { passive: true }],
    ['touchstart', onTouchStart, { passive: true }],
    ['touchend', onTouchEnd, { passive: true }],
  ];
  // The page's own is added on its own (window, capture).
  if (doc) {
    handlers.push(['pointerdown', onPress, { capture: true }]);
  }
  for (const [type, handler, options] of handlers) {
    target.addEventListener(type, handler, options);
  }
  return () => handlers.forEach(([type, handler, options]) => target.removeEventListener(type, handler, options));
}
let unlistenWindow = null;

// The dictionary in a document of the book (a chapter's, or this page for a PDF's text
// layer, within `within`): a touch selection brings the selection bar once it stops
// changing (the reader's bars hide); a right-click opens the menu, on the selection when
// it's on it, else on the word under the pointer (which it selects, so the word stays
// marked). On touch a long press's own contextmenu is left to the selection.
function watchWords(within, doc) {
  const touch = watchTouchSelection(doc, within, {
    settled(selection) {
      if (!ready.value) {
        return;
      }
      selected.value = { doc, text: selection.toString() };
      hideControls();
      lookupOpen.value = false;
    },
    cleared() {
      if (selected.value?.doc === doc) {
        selected.value = null;
      }
    },
  });
  const onContextMenu = (event) => {
    const kind = event.pointerType || touch.pointerType();
    if (!ready.value || kind === 'touch' || kind === 'pen') {
      return;
    }
    // The menu key or Shift + F10: there's no pointer, only the selection.
    const keyboard = event.button !== 2;
    const selection = doc.getSelection();
    let range = selection && !selection.isCollapsed && within.contains(selection.anchorNode) ? selection.getRangeAt(0) : null;
    // A right-click away from the selection is on another word.
    if (range && !keyboard && !inRange(range, event.clientX, event.clientY)) {
      range = null;
    }
    if (!range && !keyboard) {
      range = wordAt(doc, event.clientX, event.clientY);
      if (range) {
        selection.removeAllRanges();
        selection.addRange(range);
      }
    }
    // Off the text: the browser's own menu.
    if (!range) {
      return;
    }
    event.preventDefault();
    const rect = screenRect(range, doc);
    const point = keyboard ? { x: rect.left, y: rect.bottom } : screenPoint(event, doc);
    lookupPanel.value?.openMenu({ ...point, text: selection.toString(), rect });
  };
  within.addEventListener('contextmenu', onContextMenu);
  return () => {
    touch.stop();
    within.removeEventListener('contextmenu', onContextMenu);
  };
}
let unwatchWords = null;

// Progress ------------------------------------------------------------------------

function onRelocate({ position, reading, chapter: title, fraction: total, place: here, tocId: entry, page: label }) {
  chapter.value = title;
  fraction.value = total;
  place.value = here;
  tocId.value = entry;
  page.value = label;
  const read = reading && ready.value;
  clock?.moved(here, read);
  updateTimeLeft();
  // A definition belongs to the page it was looked up on.
  lookupOpen.value = false;
  bookmarks.update();
  if (read && position) {
    // A jump's landing keeps the bars as the jump left them; reading on from it ends
    // "Back to ...".
    if (landing) {
      landing = false;
    } else {
      hideControls();
      jumpedFrom.value = null;
    }
    writer.record(position);
  }
}

// Coming back into view, or a hint that this book's progress changed: if another device
// read since, go there. Not while a place is waiting to be sent (this reader is the one
// reading), and nothing is written until the check is done.
let checking = false;
async function recheck() {
  if (!ready.value || checking || writer.busy) {
    return;
  }
  checking = true;
  writer.hold();
  try {
    const progress = await getProgress(props.bookId);
    status.value = progress.status;
    downloads.rememberProgress(props.bookId, progress);
    const theirs = writer.newerThanKnown(progress);
    writer.know(progress);
    // Their place is in this file: go there. In another file of the edition, it waits
    // for the next time the book is opened.
    if (theirs && theirs.fileId === props.file.id) {
      writer.drop();
      await engine.restore(theirs);
    }
  } catch {
    // Offline: carry on from here.
  } finally {
    checking = false;
    writer.release();
  }
}

useLiveHints((hint) => {
  if (hint.type === 'reconnected') {
    writer.flush();
    recheck();
    bookmarks.load();
  } else if (hint.type === 'progress' && hint.bookIds?.some((id) => String(id) === String(props.bookId))) {
    // Not when the only changes were place saves from this device: this reader's own,
    // whose answers already said where the book stands.
    if (!live.ownChange(hint, props.bookId)) {
      recheck();
    }
  } else if (hint.type === 'bookmarks' && hint.fileIds.includes(props.file.id)) {
    // Bookmarks made offline have reached the server.
    bookmarks.load();
  }
});

function onVisibility() {
  if (document.visibilityState === 'hidden') {
    clock?.paused();
    writer.flush();
    reading.flush();
  } else {
    recheck();
    bookmarks.load();
  }
}

// The tab or app closing: the last place goes with keepalive, so it outlives the page.
function onPageHide() {
  writer.flush({ keepalive: true });
  reading.flush({ keepalive: true });
}

// Opening and closing -------------------------------------------------------------

onMounted(async () => {
  try {
    // Text lengths reported before the clock exists (a PDF draws its first pages while it
    // opens) wait for it.
    const earlyText = new Map();
    const callbacks = {
      onRelocate,
      onDocument: (doc) => {
        listen(doc, doc);
        watchWords(doc.documentElement, doc);
        doc.addEventListener('click', (e) => onClick(e, doc));
      },
      onText: (index, length) => {
        if (clock) {
          clock.loaded(index, length);
          updateTimeLeft();
        } else {
          earlyText.set(index, length);
        }
      },
      onLink: followingLink,
      onZoom: (value) => (zoom.value = value),
      onWaiting: (value) => (waiting.value = value),
      onGone: (error) => emit('gone', error),
      signal: opening.signal,
      // A PDF draws as it opens: the look and layout it should draw with.
      initial: { look: look(), width: root.value.clientWidth, settings: effective.value },
    };
    let opened;
    if (isComic) {
      const { openComicBook } = await import('@/reader/comicBook.js');
      opened = await openComicBook(stage.value, props.source, callbacks);
    } else if (isPdf) {
      const { openPdfBook } = await import('@/reader/pdfBook.js');
      opened = await openPdfBook(stage.value, props.source, callbacks);
    } else {
      opened = await openFoliateBook(stage.value, props.source, callbacks);
    }
    // Closed while it opened (Back straight away): nothing to show it in.
    if (closed) {
      opened.destroy();
      return;
    }
    engine = opened;
    clock = createReadingClock(engine.sizes, props.progress.readingSpeed, { minRatio: engine.minTextRatio, textless: engine.textless });
    earlyText.forEach((length, index) => clock.loaded(index, length));
    rtl.value = engine.dir === 'rtl';
    contents.value = engine.contents;
    hasPages.value = engine.pages.length > 0;
    lastPage.value = engine.lastPage;
    // A tick where each top-level entry's section starts.
    ticks.value = [...new Set(engine.contents.filter((e) => e.depth === 0 && e.index !== null).map((e) => engine.sectionStarts[e.index]))];
    applyStyles();
    applyLayout();
    resizeObserver = new ResizeObserver(applyLayout);
    resizeObserver.observe(root.value);

    // MOBI and AZW3: the server learns the sections (for its percentage) before the
    // first write. Sent on every open; the same list again changes nothing.
    if (props.file.format === 'mobi' || props.file.format === 'azw3') {
      await saveResources(props.bookId, props.file.id, engine.sizes).catch(() => {});
    }

    // The server's place in this file, else the start. Neither writes.
    writer.know(props.progress);
    const saved = props.progress.positions.find((p) => p.editionId === props.editionId && p.fileId === props.file.id);
    if (saved) {
      await engine.restore(saved);
    } else {
      await engine.start();
    }
    ready.value = true;
    writer.release();
    bookmarks.load();
    // A PDF's page area takes the keys (↓ ↑ scroll it in the scrolling layout).
    engine.focus?.();
  } catch (error) {
    failed.value = error;
  }
});

let widthObserver = null;
onMounted(() => {
  widthObserver = new ResizeObserver(() => (readerWidth.value = root.value?.clientWidth ?? 0));
  widthObserver.observe(root.value);
  unlistenWindow = listen(window, null);
  window.addEventListener('pointerdown', onPress, true);
  // Clicks in the margins around the book's text (the bars are outside the stage).
  stage.value.addEventListener('click', (e) => onClick(e, null));
  stage.value.addEventListener('dblclick', onDoubleClick);
  // A PDF's text layer (books' chapters are watched as they load).
  unwatchWords = watchWords(stage.value, document);
  document.addEventListener('visibilitychange', onVisibility);
  window.addEventListener('pagehide', onPageHide);
  // Pulling past a chapter's top or end moves through the book, never the browser's
  // pull-to-refresh or bounce.
  document.documentElement.style.overscrollBehavior = 'none';
});

let closed = false;
// Aborted when the reader closes: an engine still opening stops there.
const opening = new AbortController();
onBeforeUnmount(() => {
  closed = true;
  opening.abort();
  downloads.reading(null);
  window.removeEventListener('pagehide', onPageHide);
  window.removeEventListener('pointerdown', onPress, true);
  stopWaiting();
  document.documentElement.style.removeProperty('overscroll-behavior');
  unlistenWindow?.();
  unwatchWords?.();
  document.removeEventListener('visibilitychange', onVisibility);
  resizeObserver?.disconnect();
  widthObserver?.disconnect();
  // A comic has no search (and its engine no clearSearch).
  if (canSearch) {
    search.end();
  }
  thumbnails?.stop();
  clearTimeout(hideTimer);
  clearTimeout(wheelTimer);
  clearTimeout(wheelPullTimer);
  writer.flush();
  writer.stop();
  reading.flush();
  wideQuery.removeEventListener('change', onWideChange);
  theme.setBarColor(null);
  theme.setReadingTheme(null);
  // An engine that fails to clean up must never keep the reader from closing (an error
  // here stops the route change).
  try {
    engine?.destroy();
  } catch (error) {
    console.error('The book engine failed to close', error);
    reportError(error, 'The book engine failed to close');
  }
});

// Back: the place goes straight away (it isn't waited for).
function close() {
  writer.flush();
  emit('close');
}
</script>

<template>
  <div ref="root" class="fixed inset-0 overflow-hidden bg-surface text-on-surface">
    <div ref="stage" class="stage absolute inset-0" :style="statusRoom ? { '--status-room': statusRoom } : null" />

    <div v-if="failed" class="absolute inset-0 grid place-items-center p-6">
      <EmptyState title="Couldn’t open this book" :message="failed.message">
        <template #action>
          <Button @click="emit('close')">Back</Button>
        </template>
      </EmptyState>
    </div>

    <!-- A PDF or comic page that can't load yet: it draws by itself once the server answers. -->
    <div v-else-if="waiting" class="pointer-events-none absolute inset-0 grid place-items-center p-6" role="status">
      <EmptyState
        :icon="waitingOffline ? IconWifiOff : IconServerOff"
        :title="waitingOffline ? 'You’re offline' : 'Can’t reach the Armaria server'"
        message="This page will load when the connection is back."
      />
    </div>

    <!-- While reading: time left in the chapter, the percentage and a thin bar, in the bottom
         margin (each a setting). -->
    <div
      v-if="ready && fraction !== null && showStatus && !searchStrip && !selected"
      class="quiet pointer-events-none absolute flex flex-col gap-1.5 transition-opacity duration-base ease-standard"
      :class="controls ? 'opacity-0' : 'opacity-100'"
      :style="{ insetInline: `${sideMargin}rem` }"
      aria-hidden="true"
    >
      <div v-if="(settings.showTime && chapterLeft) || settings.showPercent" class="flex items-baseline gap-4">
        <span class="min-w-0 flex-1 text-status ellipsis">{{ settings.showTime ? chapterLeft : '' }}</span>
        <span v-if="bookmarked || settings.showPercent" class="flex items-center gap-1.5 self-center text-status">
          <Icon v-if="bookmarked" :icon="IconBookmark" class="*:fill-current" />
          <span v-if="settings.showPercent">{{ percent }}</span>
        </span>
      </div>
      <!-- Right to left, it fills from the right. -->
      <div v-if="settings.showBar" class="flex h-0.75 w-full overflow-hidden rounded-full bg-track" :class="{ 'justify-end': rtl }">
        <div class="h-full rounded-full bg-on-surface-muted" :style="{ width: `${fraction * 100}%` }" />
      </div>
    </div>

    <!-- After a search result is chosen: in the status's place (in the bottom bar while the
         bars show). -->
    <SearchStrip
      v-if="searchStrip && !selected"
      class="strip absolute transition-opacity duration-base ease-standard"
      :class="controls ? 'pointer-events-none opacity-0' : 'opacity-100'"
      :inert="controls"
      :style="{ insetInline: `${Math.max(0, sideMargin - 0.75)}rem` }"
      :position="search.position.value"
      :query="search.searched.value"
      :can-prev="canPrev"
      :can-next="canNext"
      @prev="stepResult(-1)"
      @next="stepResult(1)"
      @show="openSearch()"
      @end="search.end()"
    />

    <!-- Text selected by touch: what to do with it, docked at the bottom in the status's
         place (the bars hide while it shows). -->
    <SelectionBar
      v-if="selected"
      class="selection-bar absolute left-1/2 -translate-x-1/2"
      :can-look-up="Boolean(lookupText(selected.text))"
      :can-search="canSearch"
      @look-up="lookUpSelection"
      @search="searchSelection"
      @copy="copySelection"
    />

    <div data-bars @pointerenter="overBars = true" @pointerleave="overBars = false">
      <header
        class="top-bar absolute inset-x-0 top-0 flex items-center gap-1 border-b border-seam bg-frame px-1.5 py-1 transition-opacity duration-base ease-standard"
        :class="controls ? 'opacity-100' : 'pointer-events-none opacity-0'"
        :inert="!controls"
      >
        <IconButton :icon="IconArrowLeft" label="Back" @click="close" />
        <h1 class="min-w-0 flex-1 px-1 text-label ellipsis">{{ title }}</h1>
        <IconButton v-if="!foldContents" :icon="IconContents" :label="contentsLabel" @click="contentsOpen = true" />
        <template v-if="!foldTools">
          <IconButton v-if="canSearch" :icon="IconSearch" label="Search" @click="openSearch()" />
          <IconButton v-if="ready" :icon="IconBookmark" :filled="bookmarked" :label="bookmarkLabel" @click="bookmarks.toggle()" />
        </template>
        <Popover v-if="wide" v-model:open="settingsOpen" label="Reading settings">
          <template #trigger>
            <IconButton text="Aa" label="Reading settings" />
          </template>
          <ReadingSettings />
        </Popover>
        <IconButton v-else text="Aa" label="Reading settings" @click="settingsOpen = true" />
        <Menu v-if="foldTools">
          <template #trigger>
            <IconButton :icon="IconMore" label="More" />
          </template>
          <MenuItem v-if="foldContents" :icon="IconContents" @select="contentsOpen = true">{{ contentsLabel }}</MenuItem>
          <MenuItem v-if="canSearch" :icon="IconSearch" @select="openSearch()">Search</MenuItem>
          <MenuItem v-if="ready" :icon="IconBookmark" :filled="bookmarked" @select="bookmarks.toggle()">{{ bookmarkLabel }}</MenuItem>
        </Menu>
      </header>
      <!-- Above the scrubber the chapter (or Back to where you were) and the time left in it,
           under it the print page and the book: percentage and time left. Grey on the frame
           is on-frame-muted (on-surface-muted is under 4.5:1 there). -->
      <footer
        class="bottom-bar absolute inset-x-0 bottom-0 flex flex-col border-t border-seam bg-frame px-4.5 pt-2 transition-opacity duration-base ease-standard"
        :class="controls ? 'opacity-100' : 'pointer-events-none opacity-0'"
        :inert="!controls"
      >
        <SearchStrip
          v-if="searchStrip"
          class="-mx-3 -mt-1"
          :position="search.position.value"
          :query="search.searched.value"
          :can-prev="canPrev"
          :can-next="canNext"
          @prev="stepResult(-1)"
          @next="stepResult(1)"
          @show="openSearch()"
          @end="search.end()"
        />
        <div class="flex items-baseline gap-4 text-secondary text-on-frame-muted">
          <span class="flex min-w-0 flex-1">
            <TextButton v-if="jumpedFrom" :icon="IconUndo" @click="goBack">Back to {{ jumpedFrom.label }}</TextButton>
            <span v-else class="min-w-0 ellipsis">{{ chapter }}</span>
          </span>
          <span v-if="chapterLeft">{{ chapterLeft }}</span>
        </div>
        <Scrubber
          v-if="fraction !== null"
          :value="fraction"
          :ticks="ticks"
          :label="isComic ? 'Place in the comic' : 'Place in the book'"
          :dir="rtl ? 'rtl' : 'ltr'"
          :preview="scrubPreview"
          :value-text="scrubText"
          @commit="scrubTo"
        />
        <div class="flex items-baseline gap-4 text-secondary text-on-frame-muted">
          <span class="min-w-0 flex-1 ellipsis">{{ pageText }}</span>
          <span v-if="bookLine">{{ bookLine }}</span>
        </div>
      </footer>
    </div>

    <SidePanel v-model:open="contentsOpen" :title="contentsLabel">
      <template v-if="contents.length" #title>
        <PanelTabs v-model="contentsTab" :tabs="panelTabs" label="Contents and bookmarks" id-prefix="reader-contents" />
      </template>
      <div
        id="reader-contents-panel"
        :role="contents.length ? 'tabpanel' : undefined"
        :aria-labelledby="contents.length ? `reader-contents-tab-${contentsTab}` : undefined"
      >
        <ContentsList v-if="showingContents" :entries="contents" :current-id="tocId" :page-of="entryPage" @choose="chooseEntry" />
        <BookmarkList
          v-else
          v-model:editing="editingBookmarks"
          :entries="bookmarks.entries.value"
          :current-ids="bookmarks.here.value"
          @choose="chooseBookmark"
          @remove="(entry) => bookmarks.remove(entry.id)"
        />
      </div>
    </SidePanel>

    <BookSearch
      v-if="canSearch"
      ref="searchPanel"
      v-model:open="searchOpen"
      :search="search"
      :is-pdf="isPdf"
      :field-first="searchFieldFirst"
      :list-first="searchListFirst"
      @choose="chooseResult"
    />

    <BottomSheet v-if="!wide" v-model:open="settingsOpen" label="Reading settings">
      <ReadingSettings />
    </BottomSheet>

    <WordLookup ref="lookupPanel" v-model:open="lookupOpen" :wide="wide" :can-search="canSearch" @search="searchFor" />

    <!-- Above everything, panels and toasts included; taps go through it. -->
    <Teleport to="body">
      <div
        v-if="tintOpacity > 0"
        class="pointer-events-none fixed inset-0 z-60 bg-warm-tint mix-blend-multiply"
        :style="{ opacity: tintOpacity }"
        aria-hidden="true"
      />
    </Teleport>
  </div>
</template>

<style scoped>
/* Clear of notches and rounded corners (the page is drawn edge to edge). The book's area
   is its own layer in a chapter turn's View Transition (reader/foliateBook.js). */
.stage {
  padding: env(safe-area-inset-top) env(safe-area-inset-right) calc(env(safe-area-inset-bottom) + var(--status-room, 0rem))
    env(safe-area-inset-left);
  view-transition-name: book-page;
}

.top-bar {
  padding-top: max(0.25rem, env(safe-area-inset-top));
}

.bottom-bar {
  padding-bottom: max(1rem, env(safe-area-inset-bottom));
}

.quiet {
  bottom: max(0.625rem, env(safe-area-inset-bottom));
}

.strip {
  bottom: env(safe-area-inset-bottom);
}

.selection-bar {
  bottom: calc(env(safe-area-inset-bottom) + 0.375rem);
}
</style>

<style>
/* A turn that replaces the page (reader/pageTurn.js: a chapter turn in a book, every page
   turn in a PDF): the picture of the old page slides
   out as the new page slides in, like foliate's own turn: 300 ms on its easeOutQuad
   (1 - (1 - x)², which is exactly cubic-bezier(1/3, 2/3, 2/3, 1)), within the
   text area (`--page-turn-clip`) and by its width (`--page-turn-shift`), both
   measured as the turn starts. `swap` (the page-turn animation off) replaces it without
   moving. The rest of the screen (bars, status, the margins) changes without a crossfade. */
:root[data-page-turn]::view-transition-old(root),
:root[data-page-turn]::view-transition-new(root) {
  animation: none;
}

:root[data-page-turn]::view-transition-image-pair(book-page) {
  clip-path: var(--page-turn-clip, none);
}

:root[data-page-turn]::view-transition-old(book-page),
:root[data-page-turn]::view-transition-new(book-page) {
  animation-duration: 300ms;
  animation-timing-function: cubic-bezier(0.3333, 0.6667, 0.6667, 1);
  animation-fill-mode: both;
}

:root[data-page-turn="left"]::view-transition-old(book-page) {
  animation-name: chapter-out-left;
}

:root[data-page-turn="left"]::view-transition-new(book-page) {
  animation-name: chapter-in-right;
}

:root[data-page-turn="right"]::view-transition-old(book-page) {
  animation-name: chapter-out-right;
}

:root[data-page-turn="right"]::view-transition-new(book-page) {
  animation-name: chapter-in-left;
}

/* Scrolling: the old chapter moves up as the next comes in from below (`up`), or the
   other way back to the previous one (`down`), by the screen's height. */
:root[data-page-turn="up"]::view-transition-old(book-page) {
  animation-name: chapter-out-up;
}

:root[data-page-turn="up"]::view-transition-new(book-page) {
  animation-name: chapter-in-below;
}

:root[data-page-turn="down"]::view-transition-old(book-page) {
  animation-name: chapter-out-down;
}

:root[data-page-turn="down"]::view-transition-new(book-page) {
  animation-name: chapter-in-above;
}

:root[data-page-turn="swap"]::view-transition-old(book-page),
:root[data-page-turn="swap"]::view-transition-new(book-page) {
  animation: none;
}

@media (prefers-reduced-motion: reduce) {
  ::view-transition-old(book-page),
  ::view-transition-new(book-page) {
    animation: none !important;
  }
}

@keyframes chapter-out-left {
  to {
    transform: translateX(calc(-1 * var(--page-turn-shift, 100%)));
  }
}

@keyframes chapter-in-right {
  from {
    transform: translateX(var(--page-turn-shift, 100%));
  }
}

@keyframes chapter-out-right {
  to {
    transform: translateX(var(--page-turn-shift, 100%));
  }
}

@keyframes chapter-in-left {
  from {
    transform: translateX(calc(-1 * var(--page-turn-shift, 100%)));
  }
}

@keyframes chapter-out-up {
  to {
    transform: translateY(calc(-1 * var(--page-turn-shift, 100%)));
  }
}

@keyframes chapter-in-below {
  from {
    transform: translateY(var(--page-turn-shift, 100%));
  }
}

@keyframes chapter-out-down {
  to {
    transform: translateY(var(--page-turn-shift, 100%));
  }
}

@keyframes chapter-in-above {
  from {
    transform: translateY(calc(-1 * var(--page-turn-shift, 100%)));
  }
}
</style>
