<script setup>
import { ref } from 'vue';
import IconBookA from '~icons/lucide/book-a';
import IconBookOpen from '~icons/lucide/book-open';
import IconBookmark from '~icons/lucide/bookmark';
import IconChevronLeft from '~icons/lucide/chevron-left';
import IconChevronRight from '~icons/lucide/chevron-right';
import IconCopy from '~icons/lucide/copy';
import IconBookCheck from '~icons/lucide/book-check';
import IconDownload from '~icons/lucide/download';
import IconEllipsisVertical from '~icons/lucide/ellipsis-vertical';
import IconShieldAlert from '~icons/lucide/shield-alert';
import IconRotateCcw from '~icons/lucide/rotate-ccw';
import IconX from '~icons/lucide/x';
import IconHash from '~icons/lucide/hash';
import IconHouse from '~icons/lucide/house';
import IconImage from '~icons/lucide/image';
import IconLibrary from '~icons/lucide/library';
import IconLibraryBig from '~icons/lucide/library-big';
import IconPanelLeft from '~icons/lucide/panel-left';
import IconPencil from '~icons/lucide/pencil';
import IconPlus from '~icons/lucide/plus';
import IconSearch from '~icons/lucide/search';
import IconSun from '~icons/lucide/sun';
import IconMoon from '~icons/lucide/moon';
import IconSettings from '~icons/lucide/settings';
import IconTrash from '~icons/lucide/trash-2';
import IconUndo from '~icons/lucide/undo-2';
import IconUpload from '~icons/lucide/upload';
import IconUserRound from '~icons/lucide/user-round';
import AppMark from '@/components/AppMark.vue';
import { bookGridClasses, libraryGridClasses } from '@/ui/book.js';
import AvatarButton from '@/ui/AvatarButton.vue';
import BackTitle from '@/ui/BackTitle.vue';
import BookCard from '@/ui/BookCard.vue';
import BookCardSkeleton from '@/ui/BookCardSkeleton.vue';
import BookmarkList from '@/ui/BookmarkList.vue';
import BookRow from '@/ui/BookRow.vue';
import BottomSheet from '@/ui/BottomSheet.vue';
import Breadcrumbs from '@/ui/Breadcrumbs.vue';
import ActionBar from '@/ui/ActionBar.vue';
import Button from '@/ui/Button.vue';
import DownloadList from '@/ui/DownloadList.vue';
import DownloadRow from '@/ui/DownloadRow.vue';
import ChapterList from '@/ui/ChapterList.vue';
import ChipInput from '@/ui/ChipInput.vue';
import ChoiceGroup from '@/ui/ChoiceGroup.vue';
import ContentsList from '@/ui/ContentsList.vue';
import MatchList from '@/ui/MatchList.vue';
import CopyField from '@/ui/CopyField.vue';
import ContextMenu from '@/ui/ContextMenu.vue';
import CoverChoice from '@/ui/CoverChoice.vue';
import Definition from '@/ui/Definition.vue';
import DetailItem from '@/ui/DetailItem.vue';
import DetailList from '@/ui/DetailList.vue';
import Dialog from '@/ui/Dialog.vue';
import EmptyState from '@/ui/EmptyState.vue';
import ErrorState from '@/ui/ErrorState.vue';
import Field from '@/ui/Field.vue';
import FileDrop from '@/ui/FileDrop.vue';
import FilterChip from '@/ui/FilterChip.vue';
import FolderBrowser from '@/ui/FolderBrowser.vue';
import Icon from '@/ui/Icon.vue';
import IconButton from '@/ui/IconButton.vue';
import LibraryCard from '@/ui/LibraryCard.vue';
import LoadingState from '@/ui/LoadingState.vue';
import Spinner from '@/ui/Spinner.vue';
import Menu from '@/ui/Menu.vue';
import MenuItem from '@/ui/MenuItem.vue';
import Notice from '@/ui/Notice.vue';
import MenuLabel from '@/ui/MenuLabel.vue';
import MenuSeparator from '@/ui/MenuSeparator.vue';
import NavItem from '@/ui/NavItem.vue';
import Page from '@/ui/Page.vue';
import PageHeader from '@/ui/PageHeader.vue';
import PanelTabs from '@/ui/PanelTabs.vue';
import Popover from '@/ui/Popover.vue';
import ResultChoice from '@/ui/ResultChoice.vue';
import Scrubber from '@/ui/Scrubber.vue';
import RowLink from '@/ui/RowLink.vue';
import RowList from '@/ui/RowList.vue';
import SearchButton from '@/ui/SearchButton.vue';
import SearchDialog from '@/ui/SearchDialog.vue';
import SearchResult from '@/ui/SearchResult.vue';
import Section from '@/ui/Section.vue';
import SegmentedControl from '@/ui/SegmentedControl.vue';
import Select from '@/ui/Select.vue';
import SettingRow from '@/ui/SettingRow.vue';
import SearchStrip from '@/ui/SearchStrip.vue';
import SelectionBar from '@/ui/SelectionBar.vue';
import SidePanel from '@/ui/SidePanel.vue';
import Slider from '@/ui/Slider.vue';
import Stepper from '@/ui/Stepper.vue';
import SwatchGroup from '@/ui/SwatchGroup.vue';
import Switch from '@/ui/Switch.vue';
import TabBarItem from '@/ui/TabBarItem.vue';
import TextArea from '@/ui/TextArea.vue';
import TextButton from '@/ui/TextButton.vue';
import TileButton from '@/ui/TileButton.vue';
import { toast } from '@/ui/toast.js';
import ProgressBar from '@/ui/ProgressBar.vue';
import TextInput from '@/ui/TextInput.vue';
import TextLink from '@/ui/TextLink.vue';
import VirtualBookGrid from '@/ui/VirtualBookGrid.vue';
import ThemeSwitch from '@/ui/ThemeSwitch.vue';

// Development only (see router.js): every shared component, text class and token,
// in both themes and every size. New components are reviewed here before pages use them.

const textClasses = [
  ['text-title', 'The Hound of the Baskervilles'],
  ['text-heading', 'Continue Reading'],
  ['text-subtitle', 'Another Adventure of Sherlock Holmes'],
  ['text-reading', 'When Sir Charles Baskerville is found dead on the moor, his face twisted in terror, his friend brings the case to Baker Street.'],
  ['text-body', 'Navigation, buttons, inputs and body text. Dvořák, Brontë, García Márquez, 尾田栄一郎.'],
  ['text-label', 'A card title or form label'],
  ['text-secondary', 'Arthur Conan Doyle · 12 books'],
  ['text-log', '[2026-11-29 11:54:31.106 -06:00] [info] Library "Books": watching /library/Books for changes'],
  ['text-status', '9 min left in chapter · 34%'],
];

const colors = [
  ['frame', 'bg-frame'],
  ['surface', 'bg-surface'],
  ['seam', 'bg-seam'],
  ['control', 'bg-control'],
  ['control-hover', 'bg-control-hover'],
  ['field', 'bg-field'],
  ['nav-active', 'bg-nav-active'],
  ['track', 'bg-track'],
  ['skeleton', 'bg-skeleton'],
  ['on-surface', 'bg-on-surface'],
  ['on-surface-muted', 'bg-on-surface-muted'],
  ['on-frame-muted', 'bg-on-frame-muted'],
  ['accent', 'bg-accent'],
  ['button', 'bg-button'],
  ['button-hover', 'bg-button-hover'],
  ['switch-track', 'bg-switch-track'],
  ['knob', 'bg-knob'],
  ['raised', 'bg-raised'],
  ['popover', 'bg-popover'],
  ['tooltip', 'bg-tooltip'],
  ['scrim', 'bg-scrim'],
  ['warm-tint', 'bg-warm-tint'],
  ['cover-wash', 'bg-cover-wash'],
  ['success', 'bg-success'],
  ['warning', 'bg-warning'],
  ['danger', 'bg-danger'],
  ['danger-button', 'bg-danger-button'],
  ['warning-text', 'bg-warning-text'],
  ['danger-text', 'bg-danger-text'],
];

const radii = [
  ['cover', 'rounded-cover'],
  ['control', 'rounded-control'],
  ['card', 'rounded-card'],
  ['dialog', 'rounded-dialog'],
];

const icons = [IconHouse, IconLibrary, IconSearch, IconSettings, IconBookOpen];

// Generated stand-in covers of different shapes, so the slot fitting can be checked
// without a server.
function fakeCover(width, height, hue) {
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${width} ${height}"><rect width="100%" height="100%" fill="oklch(45% 0.12 ${hue})"/><rect x="8%" y="8%" width="84%" height="84%" fill="none" stroke="oklch(85% 0.08 ${hue})" stroke-width="${width / 80}"/></svg>`;
  return { src: `data:image/svg+xml,${encodeURIComponent(svg)}`, width, height };
}

// The action bar's demo: Download in the middle of its states, an Edit after it.
const barActions = [
  { key: 'finish', label: 'Mark as finished', icon: IconBookCheck, select: () => act('Mark as finished') },
  { key: 'download', label: 'Downloading 45%', menuLabel: 'Cancel download (45%)', tip: 'Cancel download', icon: IconDownload, select: () => act('Cancel download') },
  { key: 'edit', label: 'Edit', menuLabel: 'Edit metadata', icon: IconPencil, select: () => act('Edit') },
];

const books = [
  { id: 1, title: 'The Hound of the Baskervilles', author: 'Arthur Conan Doyle', cover: fakeCover(400, 600, 260), progress: 0.62, downloaded: true },
  { id: 2, title: 'Frankenstein', author: 'Mary Shelley', cover: fakeCover(400, 640, 150), finished: true },
  { id: 3, title: 'A Comic in Landscape', author: 'Wide Cover', cover: fakeCover(600, 420, 40) },
  { id: 4, title: 'The Wonderful Wizard of Oz', author: 'L. Frank Baum', cover: null, seriesNumber: 1, downloaded: true },
  { id: 5, title: 'The Strange Case of Dr Jekyll and Mr Hyde and Other Tales of Terror', author: 'Robert Louis Stevenson', cover: fakeCover(380, 600, 320), seriesNumber: 3 },
  { id: 6, title: 'Broken Cover', author: 'Fails to load', cover: { src: '/missing-cover.jpg', width: 400, height: 600 } },
];

// The virtual grid with two groups; the gaps in `virtualBooks` show as skeleton cards
// (a slice that hasn't arrived yet).
const virtualGroups = [
  { key: 'holmes', title: 'Sherlock Holmes', count: 7, to: '/gallery' },
  { key: 'none', title: 'No series', count: 4, to: null },
];
const virtualBooks = Array.from({ length: 11 }, (_, i) =>
  i === 5 || i === 6 ? undefined : { id: i, title: `Book ${i + 1}`, author: 'Arthur Conan Doyle', cover: fakeCover(400, 600, i * 30), seriesNumber: i < 7 ? i + 1 : null },
);

// A Home row long enough to page through, and libraries with and without covers.
const rowBooks = Array.from({ length: 16 }, (_, i) => ({ id: i, title: `Row book ${i + 1}`, author: 'Mary Shelley', cover: fakeCover(400, 600, i * 22) }));
const libraries = [
  { id: 1, name: 'Books', type: 'books', count: 12480, covers: [0, 1, 2, 3].map((i) => fakeCover(400, 600, 200 + i * 40).src) },
  { id: 2, name: 'Comics', type: 'comics', count: 1, covers: [fakeCover(400, 600, 20).src] },
  { id: 3, name: 'An empty library with a long name', type: 'books', count: 0, covers: [] },
];

const textValue = ref('');
const nameValue = ref('Mistborn');
const sortValue = ref('title');
const sortOptions = [
  { value: 'title', label: 'Title' },
  { value: 'author', label: 'Author' },
  { value: 'published', label: 'Published year' },
  { value: 'added', label: 'Date added' },
];
const typeValue = ref(null);
const switchValue = ref(true);

// Panel controls (the reader's settings).
const readingThemes = [
  { value: 'light', label: 'Light', scope: 'reading-light' },
  { value: 'sepia', label: 'Sepia', scope: 'reading-sepia' },
  { value: 'dark', label: 'Dark', scope: 'reading-dark' },
  { value: 'black', label: 'Black', scope: 'reading-black' },
];
const swatchValue = ref('sepia');
const tintValue = ref(30);
const stepValue = ref(100);
const zoomValue = ref(1);
const spacingValue = ref('normal');
const fontValue = ref('literata');
const fontOptions = [
  { value: 'source-serif', label: 'Source Serif 4 (default)', group: 'Serif' },
  { value: 'literata', label: 'Literata', group: 'Serif' },
  { value: 'inter', label: 'Inter', group: 'Sans' },
  { value: 'lexend', label: 'Lexend', group: 'Dyslexia-friendly' },
  { value: 'book', label: 'The book’s own' },
];
const spacingOptions = [
  { value: 'tight', label: 'Tight' },
  { value: 'normal', label: 'Normal' },
  { value: 'loose', label: 'Loose' },
];
const popoverOpen = ref(false);
const sheetOpen = ref(false);

// Reader navigation: the scrubber and the contents in a side panel.
const scrubValue = ref(0.34);
const scrubTicks = [0.08, 0.21, 0.3, 0.47, 0.55, 0.62, 0.81];
const scrubPreview = (f) => ({ title: `Chapter ${1 + scrubTicks.filter((t) => t <= f).length}`, detail: `${Math.floor(f * 100)}% · p. ${Math.round(f * 480)}` });
const contentsPanelOpen = ref(false);
// A comic's scrubber: page thumbnails (drawn here; the reader's come from the page endpoint at
// 320 px), a cover, two double pages, and a right-to-left one as manga reads.
const comicPages = 48;
const comicSpreads = [15, 32];
function comicPage(n) {
  const wide = comicSpreads.includes(n);
  const [w, h] = wide ? [640, 480] : [320, 480];
  const hue = (n * 37) % 360;
  const panels =
    n === 1
      ? `<rect x="0" y="0" width="${w}" height="${h}" fill="hsl(${hue} 45% 40%)"/><text x="${w / 2}" y="140" font-size="44" font-family="serif" fill="#fff" text-anchor="middle">VELVET</text>`
      : [
          [16, 16, w - 32, 150],
          [16, 178, (w - 40) / 2, 140],
          [24 + (w - 40) / 2, 178, (w - 40) / 2, 140],
          [16, 330, w - 32, 134],
        ]
          .map(([x, y, pw, ph], i) => `<rect x="${x}" y="${y}" width="${pw}" height="${ph}" fill="hsl(${(hue + i * 25) % 360} 30% ${70 - i * 8}%)" stroke="#222" stroke-width="3"/>`)
          .join('');
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}"><rect width="${w}" height="${h}" fill="#f4f1ea"/>${panels}<text x="${w - 14}" y="${h - 12}" font-size="22" font-family="sans-serif" fill="#222" text-anchor="end">${n}</text></svg>`;
  return { src: `data:image/svg+xml,${encodeURIComponent(svg)}`, width: w, height: h };
}
const comicValue = ref(0.2);
const mangaValue = ref(0.2);
const comicPageAt = (f) => Math.min(comicPages, Math.floor(f * comicPages) + 1);
const comicPreview = (f) => {
  const n = comicPageAt(f);
  return { title: `p. ${n} of ${comicPages}`, detail: `${Math.floor((n / comicPages) * 100)}%`, image: comicPage(n) };
};
const comicText = (f) => `Page ${comicPageAt(f)} of ${comicPages}`;
// Search in book: a few results for "Bennet", grouped by chapter.
const matchPanelOpen = ref(false);
const matchQuery = ref('Bennet');
const matchCurrent = ref(2);
const matchResults = [
  ['Chapter 1', 1, '“My dear Mr. ', '”, said his lady to him one day, “have you heard that Netherfield Park is let at last?”'],
  ['Chapter 1', 1, 'Mr. ', ' replied that he had not.'],
  ['Chapter 1', 2, '…and she told me all about it.” Mr. ', ' made no answer. “Do you not want to know who has taken it?”…'],
  ['Chapter 2', 4, 'Mr. ', ' was among the earliest of those who waited on Mr. Bingley. He had always intended…'],
  ['Chapter 3', 6, 'Not all that Mrs. ', ', however, with the assistance of her five daughters, could ask on the subject…'],
].map(([heading, page, pre, post], id) => ({ id, heading, headingId: heading, page: String(page), excerpt: { pre, match: 'Bennet', post } }));
const contentsEntries = [
  { id: 0, label: 'Preface', href: 'a', depth: 0 },
  { id: 1, label: 'Part One: The Gate', href: 'b', depth: 0 },
  { id: 2, label: 'Chapter 1', href: 'b', depth: 1 },
  { id: 3, label: 'Chapter 2: A chapter title long enough to wrap onto a second line', href: 'c', depth: 1 },
  { id: 4, label: 'The crossing', href: 'c#a', depth: 2 },
  { id: 5, label: 'Deeper still', href: 'c#b', depth: 3 },
  { id: 6, label: 'Deepest (the indent stops growing)', href: 'c#c', depth: 4 },
  { id: 7, label: 'Part Two: The Corridor', href: 'd', depth: 0 },
  ...Array.from({ length: 16 }, (_, i) => ({ id: 8 + i, label: `Chapter ${3 + i}`, href: `e${i}`, depth: 1 })),
];
const contentsCurrent = ref(3);
// Bookmarks: the Contents panel's second tab.
const contentsTab = ref('contents');
const contentsTabs = [
  { value: 'contents', label: 'Contents' },
  { value: 'bookmarks', label: 'Bookmarks' },
];
const bookmarkEditing = ref(false);
const bookmarked = ref(true);
const menuChoice = ref('light');
const bookmarkEntries = ref(
  [
    ['Chapter 1', 'It is a truth universally acknowledged, that a single man in possession of a good fortune, must be in want of a…', 'p. 1'],
    ['Chapter 6', 'Occupied in observing Mr. Bingley’s attentions to her sister, Elizabeth was far from suspecting that she was…', 'p. 17'],
    ['Chapter 21', 'The discussion of Mr. Collins’s offer was now nearly at an end, and Elizabeth had only to suffer from the…', 'p. 68'],
    ['Chapter 34', '“In vain have I struggled. It will not do. My feelings will not be repressed. You must allow me to tell you…', 'p. 112'],
    ['Chapter 34', 'Page 113', null],
  ].map(([heading, text, label], id) => ({ id, heading, headingId: heading, text, label })),
);

// Dictionary: a real answer from the dictionary endpoint (two headwords, examples, more
// senses than show at first), and the popover by a word.
const definition = {
  word: 'acknowledged',
  entries: [
    { headword: 'acknowledged', groups: [{ partOfSpeech: 'adjective', senses: [
      { definition: 'generally accepted', examples: [] },
      { definition: 'recognized or made known or admitted', examples: ['the acknowledged leader of the community', 'a woman of acknowledged accomplishments', 'his acknowledged error'] },
    ] }] },
    { headword: 'acknowledge', groups: [{ partOfSpeech: 'verb', senses: [
      { definition: 'declare to be true or admit the existence or reality or truth of', examples: ['He admitted his errors', 'She acknowledged that she might have forgotten'] },
      { definition: 'report the receipt of', examples: ['The program committee acknowledged the submission of the authors of the paper'] },
      { definition: 'express recognition of the presence or existence of, or acquaintance with', examples: ['He never acknowledges his colleagues when they run into him in the hallway', 'She acknowledged his complement with a smile', 'it is important to acknowledge the work of others in one’s own writing'] },
      { definition: 'express obligation, thanks, or gratitude for', examples: ['We must acknowledge the kindness she showed towards us'] },
      { definition: 'accept as legally binding and valid', examples: ['acknowledge the deed'] },
      { definition: 'accept (someone) to be what is claimed or accept his power and authority', examples: ['The Crown Prince was acknowledged as the true heir to the throne', 'We do not recognize your gods'] },
    ] }] },
  ],
};
const definitionOpen = ref(false);
const definitionWord = ref(null);
const definitionAnchor = { getBoundingClientRect: () => definitionWord.value.getBoundingClientRect() };

// Editing: the pieces the metadata dialogs are built from.
const description = ref('When Sir Charles Baskerville is found dead on the moor, his face twisted in terror, his friend Dr Mortimer brings the case to Baker Street.');
const genres = ref(['Mystery', 'Crime Fiction']);
const genreSuggestions = ['Mystery', 'Crime Fiction', 'Fantasy', 'Science Fiction', 'Horror', 'Historical Fiction', 'Thriller', 'Gothic Fiction', 'Detective and Mystery Stories'];
const roleOptions = [
  { value: 'aut', label: 'Author' },
  { value: 'ill', label: 'Illustrator' },
  { value: 'trl', label: 'Translator' },
  { value: 'edt', label: 'Editor' },
  { value: 'ctb', label: 'Contributor' },
];
const contributors = ref([
  { name: 'Arthur Conan Doyle', role: 'aut' },
  { name: 'Sidney Paget', role: 'ill' },
]);
const seriesRows = ref([{ name: 'Sherlock Holmes', position: '5' }]);
const coverPick = ref('current');
const resultPick = ref(null);
const results = [
  { key: '/books/OL1M', title: 'The Hound of the Baskervilles', subtitle: 'Another Adventure of Sherlock Holmes', details: ['Arthur Conan Doyle', '1902 · George Newnes'], cover: fakeCover(400, 600, 260) },
  { key: '/books/OL2M', title: 'The Hound of the Baskervilles', subtitle: null, details: ['Arthur Conan Doyle', '2001 · Penguin Classics'], cover: fakeCover(380, 600, 200) },
  { key: '/books/OL3M', title: 'The Hound of the Baskervilles and Other Stories of Sherlock Holmes, Collected', subtitle: null, details: ['Arthur Conan Doyle, Christopher Morley'], cover: null },
];
const failedOpen = ref(false);
const wideOpen = ref(false);
// A plain-text file in a wide dialog (Settings -> About's third-party notices).
const wideSample = [
  '='.repeat(80),
  'Armaria - Third-Party Notices',
  '='.repeat(80),
  '',
  'Vue (@vue/reactivity, @vue/runtime-core, @vue/runtime-dom, @vue/shared)',
  '  Copyright (c) 2018-present, Yuxi (Evan) You',
  '  License: MIT',
  '',
  'PDF.js (pdfjs-dist)',
  '  Copyright 2024 Mozilla Foundation',
  '  License: Apache License 2.0 (see below)',
].join('\n');
const sampleFolders = ['Audiobooks', 'Books', 'Comics', 'Manga', 'Magazines', 'Papers', 'Textbooks', 'Unsorted'].map((name) => ({ name, path: `/library/${name}` }));
const removeOpen = ref(false);
const logSample = [
  '[2026-11-29 11:54:31.106 -06:00] [info] Armaria 0.1.0 starting: data in /data, time zone America/Chicago',
  '[2026-11-29 11:54:31.371 -06:00] [warn] Skipped scanning "Test Books": /library/empty is empty (share not mounted?). Nothing was marked missing.',
  '[2026-11-29 11:58:02.904 -06:00] [error] Scanning library 3 failed.\nSystem.IO.IOException: Input/output error\n   at Armaria.Server.Scanning.LibraryWalker.Walk(String root)',
];

const dialogOpen = ref(false);
const searchOpen = ref(false);
const searchQuery = ref('');
const searchKinds = ref(['books', 'authors', 'series']);
const searchSamples = [
  { title: 'Arthur Conan Doyle', match: [0, 6], detail: '12 books', icon: IconUserRound },
  { title: 'Sherlock Holmes', match: null, detail: '9 books by Arthur Conan Doyle', icon: IconLibraryBig },
  { title: 'The Hound of the Baskervilles', match: [4, 5], detail: 'by Arthur Conan Doyle', cover: books[0].cover },
  { title: 'The Wonderful Wizard of Oz', match: null, detail: 'by L. Frank Baum', cover: {} },
];
const infoOpen = ref(false);
const saving = ref(false);
function save() {
  saving.value = true;
  setTimeout(() => {
    saving.value = false;
    dialogOpen.value = false;
  }, 1200);
}

const lastAction = ref('none yet');
// Trails for the header examples (the trail store's steps, as AppShell passes them).
const crumb = (label, link) => ({ key: label, label, href: '/gallery', link });
const bookTrail = ['Libraries', 'Big Books', 'Discworld', 'Guards! Guards!'].map((label) => crumb(label));
const longTrail = ['Home', 'The Colour of Magic', 'Terry Pratchett', 'Discworld', 'Mort', 'Neil Gaiman', 'Good Omens: The Nice and Accurate Prophecies of Agnes Nutter, Witch'].map((label) => crumb(label));
const settingsTrail = [crumb('Settings', false), crumb('About')];

function act(name) {
  lastAction.value = name;
}

const retrying = ref(false);
function retry() {
  retrying.value = true;
  setTimeout(() => (retrying.value = false), 1200);
}
</script>

<template>
  <div class="@container min-h-dvh bg-surface">
    <Page>
      <PageHeader title="Component gallery" subtitle="Every shared component, in both themes and every size">
        <template #actions>
          <ThemeSwitch />
        </template>
      </PageHeader>

      <Section title="On the frame">
        <template #aside>The header (breadcrumbs from 80rem, "← Title" below it, the app's name on a phone's top pages), sidebar (expanded and collapsed) and phone bottom bar (five tabs at 20rem)</template>
        <div class="flex flex-col gap-6">
          <!-- Desktop: the trail as breadcrumbs. Settings' step isn't a link (its tabs are
               beside the page); a long trail folds its middle, and in a short header the
               earlier steps give way before the page's name. -->
          <div class="flex h-frame items-center gap-4 border-b border-seam bg-frame px-4">
            <div class="flex min-w-0 flex-1"><Breadcrumbs :items="bookTrail" @go="(item) => act(`Go to ${item.label}`)" /></div>
            <div class="w-68"><SearchButton size="sm" @select="act('Search')" /></div>
            <ThemeSwitch />
            <AvatarButton name="robin" label="Account" />
          </div>
          <div class="flex h-frame items-center gap-4 border-b border-seam bg-frame px-4">
            <div class="flex min-w-0 flex-1"><Breadcrumbs :items="settingsTrail" @go="(item) => act(`Go to ${item.label}`)" /></div>
            <AvatarButton name="robin" label="Account" />
          </div>
          <div class="flex h-frame max-w-176 items-center gap-4 border-b border-seam bg-frame px-4">
            <div class="flex min-w-0 flex-1"><Breadcrumbs :items="longTrail" @go="(item) => act(`Go to ${item.label}`)" /></div>
            <AvatarButton name="robin" label="Account" />
          </div>
          <!-- Tablet, then a phone at 20rem (a long title cut short; a top page shows the app's name). -->
          <div class="flex h-frame max-w-176 items-center gap-4 border-b border-seam bg-frame px-4">
            <div class="flex min-w-0 flex-1"><BackTitle title="Guards! Guards!" back-label="Back to Discworld" @back="act('Back')" /></div>
            <ThemeSwitch />
            <IconButton :icon="IconSearch" label="Search" @click="act('Search')" />
            <AvatarButton name="robin" label="Account" />
          </div>
          <div class="flex flex-wrap items-start gap-6">
            <div class="flex h-frame w-80 items-center gap-4 border-b border-seam bg-frame px-4">
              <div class="flex min-w-0 flex-1"><BackTitle title="Good Omens: The Nice and Accurate Prophecies" back-label="Back to Neil Gaiman" @back="act('Back')" /></div>
              <IconButton :icon="IconSearch" label="Search" @click="act('Search')" />
              <AvatarButton name="robin" label="Account" />
            </div>
            <div class="flex h-frame w-80 items-center gap-4 border-b border-seam bg-frame px-4">
              <div class="flex min-w-0 flex-1"><AppMark /></div>
              <IconButton :icon="IconSearch" label="Search" @click="act('Search')" />
              <AvatarButton name="robin" label="Account" />
            </div>
          </div>
          <div class="flex flex-wrap items-start gap-6">
            <div class="flex w-52 flex-col gap-0.5 bg-frame p-3">
              <NavItem to="/gallery" :icon="IconHouse" label="Gallery (active)" />
              <NavItem to="/" :icon="IconLibrary" label="Libraries" />
              <NavItem to="/downloads" :icon="IconDownload" label="Downloads" />
              <NavItem to="/settings" :icon="IconSettings" label="Settings" />
            </div>
            <div class="flex w-17 flex-col gap-0.5 bg-frame p-3">
              <NavItem to="/gallery" :icon="IconHouse" label="Gallery (active)" collapsed />
              <NavItem to="/" :icon="IconLibrary" label="Libraries" collapsed />
              <NavItem to="/downloads" :icon="IconDownload" label="Downloads" collapsed />
              <NavItem to="/settings" :icon="IconSettings" label="Settings" collapsed />
            </div>
            <!-- 20rem: the narrowest phones, five tabs. -->
            <div class="grid w-80 grid-cols-5 border-t border-seam bg-frame">
              <TabBarItem to="/gallery" :icon="IconHouse" label="Home" />
              <TabBarItem to="/" :icon="IconLibrary" label="Library" />
              <TabBarItem to="/downloads" :icon="IconDownload" label="Downloads" />
              <TabBarItem :icon="IconSearch" label="Search" @select="act('Search tab')" />
              <TabBarItem to="/settings" :icon="IconSettings" label="Settings" />
            </div>
          </div>
        </div>
      </Section>

      <Section title="Text classes">
        <div class="flex flex-col gap-4">
          <div v-for="[name, sample] in textClasses" :key="name" class="flex flex-col gap-1">
            <span class="text-secondary">{{ name }}</span>
            <p :class="name">{{ sample }}</p>
          </div>
          <p class="text-body">
            A <TextLink to="/gallery">TextLink</TextLink> inside text, and an
            <TextLink href="https://openlibrary.org">outside link</TextLink>.
          </p>
        </div>
      </Section>

      <Section title="Buttons">
        <div class="flex flex-col gap-4">
          <div class="flex flex-wrap items-center gap-2">
            <Button variant="primary" :icon="IconBookOpen">Continue reading</Button>
            <Button :icon="IconPencil">Edit</Button>
            <Button variant="ghost">Ghost</Button>
            <Button variant="primary" loading>Saving</Button>
            <Button disabled>Disabled</Button>
            <Button to="/gallery">Open library</Button>
            <Button :icon="IconDownload" href="/icon-512.png" download>Download</Button>
          </div>
          <p class="text-secondary">
            “Open library” goes somewhere instead of doing something, so it’s a real link styled as a button
            (middle-click and open in new tab work). “Download” is a plain link that saves a file (`href` + `download`).
          </p>
          <div class="flex flex-wrap items-center gap-2">
            <Button variant="primary" size="sm">Small primary</Button>
            <Button size="sm" :icon="IconPlus">Small</Button>
            <Button variant="ghost" size="sm">Small ghost</Button>
          </div>
          <div class="flex flex-wrap items-center gap-2">
            <IconButton :icon="IconEllipsisVertical" label="More" variant="secondary" />
            <IconButton :icon="IconPanelLeft" label="Collapse sidebar" />
            <IconButton :icon="IconChevronLeft" label="Previous" variant="secondary" round size="sm" />
            <IconButton :icon="IconChevronRight" label="Next" variant="secondary" round size="sm" />
            <IconButton :icon="IconChevronRight" label="Next (disabled)" variant="secondary" round size="sm" disabled />
            <IconButton :icon="IconBookmark" :filled="bookmarked" :label="bookmarked ? 'Remove bookmark (filled)' : 'Add bookmark'" @click="bookmarked = !bookmarked" />
          </div>
        </div>
      </Section>

      <Section title="Inputs">
        <div class="grid max-w-xl gap-6">
          <TextInput v-model="textValue" :icon="IconSearch" type="search" clearable placeholder="Filter this library" aria-label="Filter" />
          <TextInput v-model="textValue" size="sm" placeholder="Small input" aria-label="Small input" />
          <Field label="Series name" hint="As it appears on the series page.">
            <TextInput v-model="nameValue" />
          </Field>
          <Field label="ISBN" error="An ISBN has 10 or 13 digits.">
            <TextInput model-value="978-0-12" inputmode="numeric" />
          </Field>
          <Field label="Number" hint="A field that doesn’t apply right now is disabled and faded.">
            <TextInput model-value="12" :icon="IconHash" disabled />
          </Field>
          <div class="flex flex-wrap items-center gap-2">
            <Select v-model="sortValue" :options="sortOptions" label="Sort by" prefix="Sort" />
            <Select v-model="sortValue" :options="sortOptions" label="Sort by (small)" prefix="Sort" size="sm" />
          </div>
          <Field label="Library type">
            <Select
              v-model="typeValue"
              :options="[
                { value: 'books', label: 'Books' },
                { value: 'comics', label: 'Comics' },
              ]"
            />
          </Field>
          <Switch v-model="switchValue" label="Scan for changes" hint="Watch the folder and pick up new files." />
          <Switch :model-value="false" label="Disabled switch" disabled />
        </div>
      </Section>

      <Section title="Panel controls">
        <template #aside>The reader's settings: a popover on wide screens, a bottom sheet on phones</template>
        <div class="@container grid max-w-md gap-4">
          <SwatchGroup v-model="swatchValue" label="Theme" :options="readingThemes" />
          <SettingRow label="Warm tint" wide>
            <Slider v-model="tintValue" :step="5" label="Warm tint" :value-text="(v) => `${v}%`" />
          </SettingRow>
          <SettingRow label="Font" wide>
            <Select v-model="fontValue" :options="fontOptions" label="Font" fill />
          </SettingRow>
          <SettingRow label="Size">
            <Stepper v-model="stepValue" :min="70" :max="200" :step="10" :format="(v) => `${v}%`" label="Text size" decrease="Smaller" increase="Larger" />
          </SettingRow>
          <SettingRow label="Line spacing" wide>
            <SegmentedControl v-model="spacingValue" :options="spacingOptions" label="Line spacing" fill />
          </SettingRow>
          <SettingRow label="Zoom">
            <Stepper
              v-model="zoomValue"
              :steps="[0.5, 0.75, 1, 1.25, 1.5, 2, 3, 4]"
              :format="(v) => (v === 1 ? 'Fit' : `${Math.round(v * 100)}%`)"
              label="Zoom"
              decrease="Zoom out"
              increase="Zoom in"
            />
          </SettingRow>
          <SegmentedControl v-model="spacingValue" :options="spacingOptions" label="Line spacing (full width)" fill />
          <SegmentedControl model-value="normal" :options="spacingOptions" label="Line spacing (disabled)" fill disabled />
          <div class="flex flex-wrap items-center gap-2">
            <Popover v-model:open="popoverOpen" label="Panel">
              <template #trigger>
                <IconButton text="Aa" label="Open a popover" variant="secondary" />
              </template>
              <div class="flex flex-col gap-2 px-4 pt-2 pb-5">
                <SettingRow label="Size">
                  <Stepper v-model="stepValue" :min="70" :max="200" :step="10" :format="(v) => `${v}%`" label="Text size" />
                </SettingRow>
                <SegmentedControl v-model="spacingValue" :options="spacingOptions" label="Line spacing" fill />
              </div>
            </Popover>
            <Button @click="sheetOpen = true">Open a bottom sheet</Button>
          </div>
          <BottomSheet v-model:open="sheetOpen" label="Panel">
            <div class="flex flex-col gap-2 px-4 pt-2 pb-5">
              <SwatchGroup v-model="swatchValue" label="Theme" :options="readingThemes" />
              <SettingRow label="Size">
                <Stepper v-model="stepValue" :min="70" :max="200" :step="10" :format="(v) => `${v}%`" label="Text size" />
              </SettingRow>
              <SegmentedControl v-model="spacingValue" :options="spacingOptions" label="Line spacing" fill />
              <p v-for="i in 12" :key="i" class="text-body">Row {{ i }}: the content scrolls inside the sheet at either height.</p>
            </div>
          </BottomSheet>
        </div>
      </Section>

      <Section title="Reader navigation">
        <template #aside>The reader's scrubber, and its contents in a side panel</template>
        <div class="grid max-w-xl gap-4 pt-16">
          <Scrubber
            :value="scrubValue"
            :ticks="scrubTicks"
            label="Place in the book"
            :preview="scrubPreview"
            :value-text="(f) => `${Math.floor(f * 100)}%`"
            @commit="(f) => (scrubValue = f)"
          />
          <p class="flex items-baseline gap-4 text-secondary">
            <TextButton :icon="IconUndo" @click="scrubValue = 0.34">Back to p. 43</TextButton>
            <span class="ml-auto">13 min left in chapter</span>
          </p>
          <p class="pt-40 text-secondary">A comic: page thumbnails (pages 15 and 32 are double pages)</p>
          <Scrubber :value="comicValue" label="Place in the comic" :preview="comicPreview" :value-text="comicText" @commit="(f) => (comicValue = f)" />
          <p class="pt-40 text-secondary">Manga, right to left: the fill and the thumb start at the right, ← reads on</p>
          <Scrubber dir="rtl" :value="mangaValue" label="Place in the comic" :preview="comicPreview" :value-text="comicText" @commit="(f) => (mangaValue = f)" />
          <div>
            <Button @click="contentsPanelOpen = true">Open the contents</Button>
          </div>
          <SidePanel v-model:open="contentsPanelOpen" title="Contents">
            <template #title>
              <PanelTabs v-model="contentsTab" :tabs="contentsTabs" label="Contents and bookmarks" id-prefix="gallery-contents" />
            </template>
            <div id="gallery-contents-panel" role="tabpanel" :aria-labelledby="`gallery-contents-tab-${contentsTab}`">
              <ContentsList
                v-if="contentsTab === 'contents'"
                :entries="contentsEntries"
                :current-id="contentsCurrent"
                :page-of="(e) => (e.href.includes('#') ? null : String(e.id * 23 + 1))"
                @choose="(e) => ((contentsCurrent = e.id), (contentsPanelOpen = false))"
              />
              <BookmarkList
                v-else
                v-model:editing="bookmarkEditing"
                :entries="bookmarkEntries"
                :current-ids="[2]"
                @choose="contentsPanelOpen = false"
                @remove="(e) => (bookmarkEntries = bookmarkEntries.filter((b) => b.id !== e.id))"
              />
            </div>
          </SidePanel>
        </div>
      </Section>

      <Section title="Bookmarks">
        <template #aside>The Contents panel's Bookmarks tab (open the contents above): with no bookmarks left</template>
        <div class="max-w-sm rounded-card bg-surface">
          <BookmarkList :entries="[]" />
        </div>
      </Section>

      <Section title="Dictionary">
        <template #aside>The reader's definitions (a popover by the word from 48rem, a sheet on phones), and its right-click menu</template>
        <div class="grid gap-4 md:grid-cols-2">
          <div class="max-w-100 rounded-dialog bg-surface pt-2 ring-1 ring-popover-edge">
            <Definition word="acknowledged" :result="definition" />
          </div>
          <div class="flex max-w-100 flex-col gap-4">
            <div class="rounded-dialog bg-surface pt-2 ring-1 ring-popover-edge"><Definition word="Netherfield" :result="{ word: 'Netherfield', entries: [] }" /></div>
            <div class="rounded-dialog bg-surface pt-2 ring-1 ring-popover-edge"><Definition word="possession" status="failed" /></div>
            <div class="rounded-dialog bg-surface pt-2 ring-1 ring-popover-edge"><Definition word="possession" status="loading" /></div>
          </div>
        </div>
        <ContextMenu>
          <p class="max-w-xl text-reading">
            It is a truth universally
            <span ref="definitionWord" class="bg-accent/30">acknowledged</span>, that a single man in possession of a good fortune, must be in want of a
            wife. (Right-click here for the menu.)
          </p>
          <template #menu>
            <MenuItem :icon="IconBookA" @select="definitionOpen = true">Look up “acknowledged”</MenuItem>
            <MenuItem :icon="IconCopy" @select="act('Copy')">Copy</MenuItem>
          </template>
        </ContextMenu>
        <div>
          <Button @click="definitionOpen = true">Show the popover by the word</Button>
        </div>
        <Popover v-model:open="definitionOpen" :anchor="definitionAnchor" align="center" label="Definition of “acknowledged”">
          <Definition word="acknowledged" :result="definition" />
        </Popover>
      </Section>

      <Section title="Selection bar">
        <template #aside>What to do with text selected by touch in the reader; the reader centres it at the bottom of the screen</template>
        <div class="grid max-w-sm gap-4">
          <SelectionBar @look-up="toast('Look up')" @search="toast('Search')" @copy="toast('Copied')" />
          <SelectionBar :can-look-up="false" @search="toast('Search')" @copy="toast('Copied')" />
          <SelectionBar :can-look-up="false" :can-search="false" @copy="toast('Copied')" />
        </div>
      </Section>

      <Section title="Search in book">
        <template #aside>The reader's search panel (a SidePanel with a field on top) and the strip for stepping through results</template>
        <div class="grid max-w-xl gap-4">
          <SearchStrip
            :position="`${matchCurrent + 1} of ${matchResults.length}`"
            query="Bennet"
            :can-prev="matchCurrent > 0"
            :can-next="matchCurrent < matchResults.length - 1"
            @prev="matchCurrent--"
            @next="matchCurrent++"
            @show="matchPanelOpen = true"
            @end="matchCurrent = 0"
          />
          <SearchStrip position="999 of 1,000+" query="a single man of large fortune" />
          <SearchStrip position="42 results" query="Netherfield" :can-prev="false" />
          <div>
            <Button @click="matchPanelOpen = true">Open the results</Button>
          </div>
          <SidePanel v-model:open="matchPanelOpen" title="Search">
            <template #top>
              <div class="px-4 pt-1 pb-3">
                <TextInput v-model="matchQuery" type="search" clearable :icon="IconSearch" placeholder="Search in book" aria-label="Search in book" />
              </div>
              <p class="px-4 pb-2 text-secondary">{{ matchResults.length }} results</p>
            </template>
            <MatchList :results="matchResults" :current-id="matchCurrent" @choose="(r) => ((matchCurrent = r.id), (matchPanelOpen = false))" />
          </SidePanel>
        </div>
      </Section>

      <Section title="Reading themes">
        <template #aside>The reader's tokens under each theme's class (on &lt;body&gt; while it's open)</template>
        <div class="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <div v-for="t in readingThemes" :key="t.value" :class="t.scope" class="flex flex-col gap-3 rounded-card bg-surface p-4 text-on-surface ring-1 ring-cover-edge">
            <div class="flex items-center justify-between gap-2 rounded-control bg-frame px-3 py-2">
              <span class="text-label">{{ t.label }}</span>
              <span class="text-secondary text-on-frame-muted">34%</span>
            </div>
            <p class="text-reading">Orchard found old long they whispered.</p>
            <p class="text-secondary">Muted text on the page</p>
            <SegmentedControl :model-value="'normal'" :options="spacingOptions" :label="`${t.label} segments`" fill />
            <div class="flex items-center gap-2">
              <Button variant="primary" size="sm">Button</Button>
              <span class="text-body text-accent">Link</span>
            </div>
            <Switch :model-value="true" :label="`${t.label} switch`" />
          </div>
          <div class="reading-sepia relative h-12 overflow-hidden rounded-card bg-surface ring-1 ring-cover-edge sm:col-span-2 lg:col-span-4">
            <div class="absolute inset-0 bg-warm-tint opacity-35 mix-blend-multiply" />
            <p class="relative p-3 text-body text-on-surface">Warm tint at its strongest, over sepia</p>
          </div>
        </div>
      </Section>

      <Section title="Editing">
        <div class="grid max-w-xl gap-8">
          <Field label="Description">
            <TextArea v-model="description" maxlength="20000" />
          </Field>
          <Field label="Genres" hint="Press Enter or a comma to add one.">
            <ChipInput v-model="genres" :suggestions="genreSuggestions" placeholder="Add a genre" />
          </Field>
          <RowList v-model="contributors" label="Contributors" item-label="Contributor" add-label="Add contributor" :create="() => ({ name: '', role: 'aut' })">
            <template #row="{ item, label }">
              <div class="w-full sm:w-auto sm:min-w-48 sm:flex-1"><TextInput v-model="item.name" :aria-label="`${label} name`" /></div>
              <div class="min-w-0 flex-1 sm:w-40 sm:flex-none"><Select v-model="item.role" :options="roleOptions" :label="`${label} role`" fill /></div>
            </template>
          </RowList>
          <RowList
            v-model="seriesRows"
            label="Series"
            item-label="Series"
            add-label="Add series"
            :create="() => ({ name: '', position: '' })"
            error="A series position is 0 or more, like 1 or 2.5."
          >
            <template #row="{ item, label }">
              <div class="min-w-0 flex-1"><TextInput v-model="item.name" :aria-label="`${label} name`" /></div>
              <div class="w-24"><TextInput v-model="item.position" :icon="IconHash" inputmode="decimal" :aria-label="`${label} position`" /></div>
            </template>
          </RowList>
        </div>
        <ChoiceGroup v-model="coverPick" label="Cover" class="grid max-w-xl grid-cols-3 gap-2 sm:grid-cols-4">
          <CoverChoice value="current" label="Current, from the file" :cover="books[0].cover" :title="books[0].title" />
          <CoverChoice value="ol1" label="Open Library" :cover="fakeCover(400, 620, 30)" :title="books[0].title" />
          <CoverChoice value="ol2" label="Open Library, other edition" :cover="fakeCover(600, 420, 90)" :title="books[0].title" />
          <TileButton :icon="IconUpload" label="Upload" @click="act('Upload')" />
          <CoverChoice value="none" label="No cover" :title="books[0].title" author="Arthur Conan Doyle" />
        </ChoiceGroup>
        <FolderBrowser class="h-84 max-w-xl" path="/library" parent="/" :folders="sampleFolders" @open="act" />
        <ChoiceGroup v-model="resultPick" label="Matches" class="flex max-w-xl flex-col gap-1">
          <ResultChoice v-for="result in results" :key="result.key" :value="result.key" :title="result.title" :subtitle="result.subtitle" :details="result.details" :cover="result.cover" />
        </ChoiceGroup>
      </Section>

      <Section title="Log text">
        <div class="flex max-w-3xl flex-col gap-1 rounded-card bg-control p-4">
          <p v-for="line in logSample" :key="line" class="text-log break-words whitespace-pre-wrap">{{ line }}</p>
        </div>
      </Section>

      <Section title="Menus">
        <template #aside>Last picked: {{ lastAction }}</template>
        <div class="flex flex-wrap items-start gap-6">
          <Menu>
            <template #trigger>
              <IconButton :icon="IconEllipsisVertical" label="More" variant="secondary" />
            </template>
            <MenuLabel>The Hound of the Baskervilles</MenuLabel>
            <MenuItem :icon="IconSearch" @select="act('Identify')">Identify</MenuItem>
            <MenuItem :icon="IconPencil" @select="act('Edit metadata')">Edit metadata</MenuItem>
            <MenuItem :icon="IconImage" @select="act('Change cover')">Change cover</MenuItem>
            <MenuItem :icon="IconBookmark" :filled="bookmarked" @select="bookmarked = !bookmarked">{{ bookmarked ? 'Remove bookmark (filled)' : 'Add bookmark' }}</MenuItem>
            <MenuSeparator />
            <MenuItem :icon="IconSun" :checked="menuChoice === 'light'" @select="menuChoice = 'light'">Light (a checked choice)</MenuItem>
            <MenuItem :icon="IconMoon" :checked="menuChoice === 'dark'" @select="menuChoice = 'dark'">Dark</MenuItem>
            <MenuSeparator />
            <MenuItem :icon="IconTrash" danger @select="act('Remove')">Remove</MenuItem>
          </Menu>
          <ContextMenu>
            <div class="grid h-32 w-72 place-items-center rounded-card bg-control text-body text-on-frame-muted">
              Right-click or long-press here
            </div>
            <template #menu>
              <MenuItem :icon="IconSearch" @select="act('Identify (context)')">Identify</MenuItem>
              <MenuItem :icon="IconPencil" @select="act('Edit metadata (context)')">Edit metadata</MenuItem>
              <MenuItem disabled>Disabled item</MenuItem>
            </template>
          </ContextMenu>
        </div>
      </Section>

      <Section title="Dialogs">
        <div class="flex flex-wrap gap-2">
          <Button @click="dialogOpen = true">Edit metadata</Button>
          <Button @click="infoOpen = true">Show info</Button>
          <Button @click="wideOpen = true">Wide (a text file)</Button>
          <Button @click="failedOpen = true">Save fails</Button>
          <Button @click="removeOpen = true">Remove library</Button>
          <Button @click="toast('Metadata saved')">Show a toast</Button>
          <Button @click="toast('Password changed. You’ve been signed out on your other devices.')">Show a long toast</Button>
          <Button @click="toast('Added “Dune” to Books', { to: '/gallery', label: 'View' })">Show a toast with a link</Button>
          <Button @click="searchOpen = true">Search</Button>
        </div>
        <Dialog v-model:open="dialogOpen" title="Edit metadata" :busy="saving" @action="save">
          <div class="flex flex-col gap-6">
            <Field label="Title"><TextInput model-value="The Hound of the Baskervilles" /></Field>
            <Field label="Subtitle"><TextInput model-value="Another Adventure of Sherlock Holmes" /></Field>
            <Field label="Sort by"><Select v-model="sortValue" :options="sortOptions" /></Field>
          </div>
        </Dialog>
        <Dialog v-model:open="failedOpen" title="Refresh metadata" action="Refresh" error="Open Library couldn’t be reached. Nothing was changed; try again later.">
          <p class="text-body">Title, subtitle, description, genres, publisher, year, page count and ISBN are replaced wherever Open Library has them.</p>
        </Dialog>
        <Dialog v-model:open="removeOpen" title="Remove Big Books?" action="Remove library" danger>
          <p class="text-body">
            Armaria will forget this library’s 12,480 books, including everyone’s reading progress and any metadata edits. The files in
            /library/Books stay on disk.
          </p>
        </Dialog>
        <Dialog v-model:open="wideOpen" title="Third-party notices" :action="null" wide>
          <pre class="text-log break-words whitespace-pre-wrap">{{ wideSample }}</pre>
        </Dialog>
        <Dialog v-model:open="infoOpen" title="About this file" description="A dialog with no primary action." :action="null">
          <DetailList>
            <DetailItem label="Format" value="EPUB" />
            <DetailItem label="Size" value="1.2 MB" />
          </DetailList>
        </Dialog>
        <SearchDialog
          v-model:open="searchOpen"
          v-model:query="searchQuery"
          placeholder="Search books, authors and series"
          :busy="searchQuery === 'busy'"
          :total="searchQuery ? searchSamples.length + 2 : 0"
          :items="searchSamples"
          :results-key="searchQuery"
          @choose="(i) => act(`Open ${searchSamples[i].title}`)"
        >
          <template #filters>
            <FilterChip :pressed="searchKinds.length === 3" @toggle="searchKinds = searchKinds.length === 3 ? [] : ['books', 'authors', 'series']">All</FilterChip>
            <FilterChip
              v-for="kind in ['books', 'authors', 'series']"
              :key="kind"
              :pressed="searchKinds.includes(kind)"
              @toggle="searchKinds = searchKinds.includes(kind) ? searchKinds.filter((k) => k !== kind) : [...searchKinds, kind]"
            >
              {{ kind[0].toUpperCase() + kind.slice(1) }}
            </FilterChip>
          </template>
          <template #item="{ item }">
            <SearchResult :title="item.title" :title-match="item.match" :detail="item.detail" :cover="item.cover" :icon="item.icon" />
          </template>
          <template #empty>Type anything (or "busy") to see results; the last two rows are still loading.</template>
        </SearchDialog>
      </Section>

      <Section title="Details">
        <DetailList>
          <DetailItem label="Published" value="1902" />
          <DetailItem label="Publisher" value="George Newnes" />
          <DetailItem label="Genres"><TextLink to="/gallery">Mystery</TextLink>, <TextLink to="/gallery">Detective</TextLink></DetailItem>
          <DetailItem label="Translator" :value="null" />
          <DetailItem label="ISBN" value="9780141034324" />
        </DetailList>
      </Section>

      <Section title="Row links">
        <template #aside>Rows that open a page of their own (Settings → Users)</template>
        <ul class="flex max-w-xl flex-col">
          <li><RowLink to="/gallery" title="robert" detail="Admin · You · Last active just now" /></li>
          <li><RowLink to="/gallery" title="A rather long username that has to stop somewhere before the chevron" detail="User · Never signed in" /></li>
          <li><RowLink to="/gallery" title="ada" /></li>
        </ul>
      </Section>

      <Section title="Books">
        <template #aside>Cover shapes, progress, finished, series numbers, no cover, a broken cover, downloaded (the mark at the bottom right)</template>
        <div :class="bookGridClasses">
          <BookCard
            v-for="book in books"
            :key="book.id"
            to="/gallery"
            :title="book.title"
            :author="book.author"
            :cover="book.cover"
            :progress="book.progress"
            :finished="book.finished"
            :series-number="book.seriesNumber"
            :downloaded="book.downloaded"
          >
            <template #menu>
              <MenuItem :icon="IconSearch" @select="act(`Identify ${book.title}`)">Identify</MenuItem>
              <MenuItem :icon="IconPencil" @select="act(`Edit ${book.title}`)">Edit metadata</MenuItem>
              <MenuItem :icon="IconImage" @select="act(`Cover of ${book.title}`)">Change cover</MenuItem>
            </template>
          </BookCard>
        </div>
      </Section>

      <Section title="Progress bar">
        <template #aside>In progress, just started, finished</template>
        <div class="flex max-w-120 flex-col gap-4">
          <ProgressBar :value="0.34" />
          <ProgressBar :value="0.02" />
          <ProgressBar finished label="Finished" />
        </div>
      </Section>

      <Section title="Action bar">
        <template #aside>A page's buttons on one line; what doesn't fit moves into the ⋮ (narrow the window to see it)</template>
        <div class="flex flex-col gap-6">
          <ActionBar :primary="{ label: 'Continue reading', icon: IconBookOpen, select: () => act('Continue reading') }" :actions="barActions">
            <template #menu>
              <MenuItem :icon="IconSearch" @select="act('Identify')">Identify</MenuItem>
            </template>
          </ActionBar>
          <div class="w-80 border border-dashed border-seam p-2">
            <ActionBar :primary="{ label: 'Continue reading', icon: IconBookOpen, select: () => act('Continue reading') }" :actions="barActions" />
          </div>
        </div>
      </Section>

      <Section title="Downloads">
        <template #aside>Rows still downloading or waiting: as many columns as fit, one on phones</template>
        <div class="flex flex-col gap-6">
          <DownloadList>
            <DownloadRow title="The Black Swordsman" detail="45% · 10 of 22 MB" :progress="0.45">
              <template #actions>
                <Menu>
                  <template #trigger><IconButton :icon="IconEllipsisVertical" label="More" /></template>
                  <MenuItem :icon="IconX" @select="act('Cancel download')">Cancel download</MenuItem>
                </Menu>
              </template>
            </DownloadRow>
            <DownloadRow title="The Wonderful Wizard of Oz" detail="Waiting" :progress="0" />
            <DownloadRow title="A Very Long Title That Has To Be Cut Short Somewhere On A Phone" detail="Download failed">
              <template #actions>
                <Button size="sm" :icon="IconRotateCcw" @click="act('Retry')">Retry</Button>
              </template>
            </DownloadRow>
          </DownloadList>
        </div>
      </Section>

      <Section title="Chapter list">
        <template #aside>A comic series' chapters under volume headers; the last group has no volume yet</template>
        <ChapterList
          headers
          :groups="[
            {
              key: '1',
              title: 'Volume 1',
              detail: 'Chapters 1–3 · 2 of 3 read',
              cover: null,
              rows: [
                { key: 1, to: '/gallery', number: 'Ch. 1', title: 'Arrival', status: 'finished' },
                { key: 2, to: '/gallery', number: 'Ch. 2', title: 'The Night Shift', status: 'finished' },
                { key: 3, to: '/gallery', number: 'Ch. 3', title: 'Signal Lost', status: 'in_progress', progress: 0.45 },
              ],
            },
            {
              key: 'none',
              title: 'Not in a volume yet',
              detail: 'Chapters 4–5',
              cover: null,
              rows: [
                { key: 4, to: '/gallery', number: 'Ch. 4', title: 'Station 0068 ch004', status: 'unread', detail: '22 pages' },
                { key: 5, to: '/gallery', number: 'Ch. 4.5', title: 'Interlude', status: 'unread', detail: '12 pages' },
              ],
            },
          ]"
        />
      </Section>

      <BookRow title="Book row" :items="rowBooks.length">
        <BookCard v-for="book in rowBooks" :key="book.id" to="/gallery" :title="book.title" :author="book.author" :cover="book.cover" />
      </BookRow>

      <Section title="Book row (loading)">
        <template #aside>The heading as a bar, the arrows out of sight</template>
        <BookRow loading :items="8">
          <BookCardSkeleton v-for="i in 8" :key="i" />
        </BookRow>
      </Section>

      <Section title="Library cards">
        <template #aside>Four covers, one cover, none</template>
        <div :class="libraryGridClasses">
          <LibraryCard
            v-for="library in libraries"
            :key="library.id"
            to="/gallery"
            :name="library.name"
            :type="library.type"
            :count="library.count"
            :covers="library.covers"
          />
        </div>
      </Section>

      <Section title="Virtual grid">
        <template #aside>Grouped, with two books still loading</template>
        <VirtualBookGrid :total="11" :groups="virtualGroups" :books="virtualBooks">
          <template #card="{ book }">
            <BookCard to="/gallery" :title="book.title" :author="book.author" :cover="book.cover" :series-number="book.seriesNumber" />
          </template>
        </VirtualBookGrid>
      </Section>

      <Section title="Spinner">
        <template #aside>A wait with nothing to draw yet (the app before it knows who's signed in); pages use skeletons</template>
        <div class="grid h-32 place-items-center"><Spinner /></div>
      </Section>

      <Section title="Empty and error">
        <div class="grid gap-6 md:grid-cols-2">
          <EmptyState :icon="IconLibrary" title="No libraries yet" message="Add a library to start browsing your books.">
            <template #action>
              <Button variant="primary" :icon="IconPlus">Add library</Button>
            </template>
          </EmptyState>
          <ErrorState message="The server didn’t answer. Check that it’s running." :retrying="retrying" @retry="retry" />
          <!-- A request that never reached the server: "You're offline" with no connection,
               else "Can't reach the Armaria server" (Go to Downloads once that page exists). -->
          <ErrorState title="Couldn’t load this book" :error="{ unreachable: true }" :retrying="retrying" @retry="retry" />
        </div>
      </Section>

      <Section title="Copy field">
        <template #aside>Something to type into another device (an e-reader's password and addresses), with Copy</template>
        <div class="flex max-w-md flex-col gap-5">
          <CopyField label="Password" value="maple orbit crisp lunar" large />
          <CopyField label="KOReader sync server" value="http://192.168.1.20:5280/kosync" />
        </div>
      </Section>

      <Section title="Notice">
        <template #aside>A quiet note about the page, under its header (the Downloads page's install notice): plain text at a reading width</template>
        <Notice title="Install Armaria to keep your downloads" :icon="IconShieldAlert">
          Browsers can clear downloads from websites that aren’t installed. Use your browser’s Install option, or on iPhone,
          Share → Add to Home Screen.
        </Notice>
      </Section>

      <Section title="File drop">
        <template #aside>One file, dropped or chosen (the upload dialog); a check running first and a reason it can't be used take its place at the same height</template>
        <div class="grid max-w-5xl gap-4 md:grid-cols-3">
          <FileDrop label="Drop a book here" hint="EPUB, AZW3, MOBI or PDF, up to 1 GB" @pick="(file) => act(`Picked ${file.name}`)" @several="act('Several dropped')" />
          <FileDrop busy="Checking this library’s folder…" />
          <FileDrop :problem="{ title: 'Armaria can’t add files to Archive', message: 'Its folder is read-only. Whoever runs this server can change that where the folder is mounted.' }" />
        </div>
      </Section>

      <Section title="Page header">
        <template #aside>The title, #beside right after it (a library's Upload), the count at the right edge</template>
        <PageHeader title="Books">
          <template #beside>
            <IconButton :icon="IconUpload" label="Upload" variant="secondary" @click="act('Upload')" />
          </template>
          <template #meta>1,204 books</template>
        </PageHeader>
        <PageHeader title="The Collected Works of an Author Whose Library Has a Very Long Name Indeed, Volume the First">
          <template #beside>
            <IconButton :icon="IconUpload" label="Upload" variant="secondary" @click="act('Upload')" />
          </template>
          <template #meta>12 books</template>
        </PageHeader>
      </Section>

      <Section title="Loading: grid">
        <LoadingState kind="grid" :count="6" />
      </Section>

      <Section title="Loading: row">
        <LoadingState kind="row" :count="10" />
      </Section>

      <Section title="Loading: book">
        <LoadingState kind="book" />
      </Section>

      <Section title="Loading: browser">
        <template #aside>An author’s page (toolbar)</template>
        <LoadingState kind="browser" toolbar :count="6" />
      </Section>

      <Section title="Loading: browser">
        <template #aside>A series’ page (subtitle, actions)</template>
        <LoadingState kind="browser" subtitle actions :count="6" />
      </Section>

      <Section title="Loading: lines">
        <LoadingState kind="lines" />
      </Section>

      <Section title="Colors">
        <div class="grid grid-cols-2 gap-4 sm:grid-cols-4 lg:grid-cols-6">
          <div v-for="[name, swatch] in colors" :key="name" class="flex flex-col gap-2">
            <div class="h-12 rounded-control border border-seam" :class="swatch" />
            <span class="text-secondary">{{ name }}</span>
          </div>
        </div>
      </Section>

      <Section title="Radius">
        <div class="flex flex-wrap gap-6">
          <div v-for="[name, radius] in radii" :key="name" class="flex flex-col gap-2">
            <div class="size-20 bg-control" :class="radius" />
            <span class="text-secondary">{{ name }}</span>
          </div>
        </div>
      </Section>

      <Section title="Icons">
        <div class="flex flex-wrap items-center gap-6 text-body">
          <Icon v-for="(icon, i) in icons" :key="i" :icon="icon" />
        </div>
      </Section>
    </Page>
  </div>
</template>
