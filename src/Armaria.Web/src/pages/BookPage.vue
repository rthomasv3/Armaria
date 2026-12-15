<script setup>
import { computed, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import IconBookCheck from '~icons/lucide/book-check';
import IconBookOpen from '~icons/lucide/book-open';
import IconChevronLeft from '~icons/lucide/chevron-left';
import IconChevronRight from '~icons/lucide/chevron-right';
import IconRotateCcw from '~icons/lucide/rotate-ccw';
import IconUndo2 from '~icons/lucide/undo-2';
import IconDownload from '~icons/lucide/download';
import IconPlus from '~icons/lucide/plus';
import IconTrash2 from '~icons/lucide/trash-2';
import IconHardDriveDownload from '~icons/lucide/hard-drive-download';
import IconPencil from '~icons/lucide/pencil';
import { fileDownloadUrl, getBook } from '@/api/books.js';
import { directionNames, numberLabel } from '@/api/comics.js';
import { getProgress } from '@/api/progress.js';
import BookMenuItems from '@/components/books/BookMenuItems.vue';
import Byline from '@/components/books/Byline.vue';
import { editionOptions as optionsFor, roleNames } from '@/components/books/editing.js';
import { dateText, lastReadText, markFinished, percentText, startBookOver, timeLeftText } from '@/components/books/reading.js';
import { usePageTitle } from '@/composables/usePageTitle.js';
import { sizeText } from '@/offline/sizes.js';
import { pickFile, readableFormats } from '@/reader/bookFile.js';
import { contentReady } from '@/scroll.js';
import { useResource } from '@/composables/useResource.js';
import { names, useLiveHints } from '@/composables/useLiveHints.js';
import { useBookActionsStore } from '@/stores/bookActions.js';
import { useDownloadsStore } from '@/stores/downloads.js';
import { useSessionStore } from '@/stores/session.js';
import { useUploadStore } from '@/stores/upload.js';
import { libraryParents } from '@/stores/trail.js';
import BookCover from '@/ui/BookCover.vue';
import ActionBar from '@/ui/ActionBar.vue';
import Button from '@/ui/Button.vue';
import DetailItem from '@/ui/DetailItem.vue';
import DetailList from '@/ui/DetailList.vue';
import EmptyState from '@/ui/EmptyState.vue';
import Icon from '@/ui/Icon.vue';
import ErrorState from '@/ui/ErrorState.vue';
import LoadingState from '@/ui/LoadingState.vue';
import Menu from '@/ui/Menu.vue';
import Page from '@/ui/Page.vue';
import ProgressBar from '@/ui/ProgressBar.vue';
import Section from '@/ui/Section.vue';
import Select from '@/ui/Select.vue';
import TextButton from '@/ui/TextButton.vue';
import TextLink from '@/ui/TextLink.vue';
import { toast } from '@/ui/toast.js';

// One book: the cover beside (or, in a narrow content area, above) the title, series,
// authors, description, details and formats. Book-level fields are shared; the cover,
// details and formats are one edition's, picked with a switcher when there's more than
// one (?edition= in the URL). Edit and the ⋮ menu (Identify, Change cover, Refresh) open
// the book dialogs for the edition shown; what they save shows here at once, and other
// changes (a scan, another device, a cover arriving) through live-updates hints.
//
// Reading: the actions follow the status:
//   not started  Read, Mark as finished
//   in progress  Continue reading, Mark as finished; Start over and Mark as unread in ⋮
//   finished     Read again (starts the edition over, then opens it), Mark as unread
// Read / Continue reading open the edition shown when one was picked (?edition=), else
// the one read last; each format in Formats has its own Read. The progress card under the
// actions: the book's status and dates, with the percentage and last read of the edition
// shown (or, when only another edition was read, that one, named).
const route = useRoute();
const router = useRouter();
const book = useResource(() => route.params.bookId, getBook);
const progress = useResource(() => route.params.bookId, getProgress);
// Let Back restore the scroll position once the page is drawn (or its error is).
watch(
  () => !book.loading.value && !progress.loading.value,
  (settled) => settled && contentReady(),
  { immediate: true, flush: 'post' },
);
// With no trail to go on: its library, then its series (a comic's, or its first).
usePageTitle(() => book.data.value?.title, {
  parents: () => {
    const data = book.data.value;
    if (!data) {
      return null;
    }
    const series = data.comic?.seriesId
      ? { id: data.comic.seriesId, name: data.comic.seriesName }
      : (data.series?.[0] ?? null);
    const seriesStep = series ? [{ key: `/series/${series.id}`, to: `/series/${series.id}`, title: series.name }] : [];
    return [...libraryParents(data.libraryId), ...seriesStep];
  },
});

const edition = computed(() => {
  const editions = book.data.value?.editions ?? [];
  return editions.find((e) => String(e.id) === route.query.edition) ?? editions[0] ?? null;
});

const editionOptions = computed(() => optionsFor(book.data.value?.editions ?? []));

const actions = useBookActionsStore();
watch(
  () => actions.changed,
  (changed) => {
    if (changed && String(changed.id) === String(route.params.bookId)) {
      book.data.value = changed;
    }
  },
);

// Fetched again behind the page when a hint names this book (removed: the not-found
// state), or anything may have changed.
useLiveHints((hint) => {
  const id = [route.params.bookId];
  if (
    (hint.type === 'books' && (names(hint.updated, id) || names(hint.removed, id))) ||
    hint.type === 'libraries' ||
    hint.type === 'reconnected'
  ) {
    book.refresh();
  }
  if ((hint.type === 'progress' && names(hint.bookIds, id)) || hint.type === 'reconnected') {
    progress.refresh();
  }
});

function pickEdition(id) {
  router.replace({ query: { ...route.query, edition: id === String(book.data.value.editions[0].id) ? undefined : id } });
}

// Read: shown when the edition has a file the reader can open.
const readLink = computed(() =>
  pickFile(edition.value)
    ? { name: 'read', params: { bookId: book.data.value.id }, query: route.query.edition ? { edition: route.query.edition } : {} }
    : null,
);

// Download: the file Read would open, of the edition shown when
// one was picked. The button follows the book's download through every state.
const downloads = useDownloadsStore();
const downloadRecord = computed(() => (book.data.value ? downloads.forBook(book.data.value.id) : null));
const starting = ref(false);
const downloadState = computed(() => (starting.value && !downloadRecord.value ? 'waiting' : downloads.buttonState(downloadRecord.value)));
const downloadProgress = computed(() => Math.floor(downloads.progressOf(downloadRecord.value) * 100));
const cancelDownload = () => downloadRecord.value && downloads.remove(downloadRecord.value.fileId);
const retryDownload = () => downloads.retry(downloadRecord.value.fileId);
// The action bar's button only starts a download or removes a finished one. In between,
// the line under the bar has it (downloadLine).
const downloadAction = computed(() => {
  if (downloadState.value === 'none') {
    return { key: 'download', label: 'Download', icon: IconDownload, select: download };
  }
  return downloadState.value === 'done' ? { key: 'download', label: 'Remove download', icon: IconTrash2, select: cancelDownload } : null;
});
// A download on its way, or one that stopped, shown the way the reading progress above it
// is: a bar, a line saying where it stands, a quieter line when there's more to say, and
// under them what can be done about it. null otherwise.
const downloadLine = computed(() => {
  const record = downloadRecord.value;
  const amounts = record?.size ? ` · ${downloadProgress.value}% · ${sizeText(record.received)} of ${sizeText(record.size)}` : '';
  const progress = downloads.progressOf(record);
  switch (downloadState.value) {
    case 'waiting':
      return { text: `Waiting to download${record?.size ? ` · ${sizeText(record.size)}` : ''}`, progress };
    case 'downloading':
      return { text: `Downloading${amounts}`, progress };
    case 'paused':
      return { text: `Download paused${amounts}`, note: 'It carries on when the connection is back.', progress };
    case 'failed':
      return { text: 'Download failed', progress: null, retry: true };
    case 'space':
      return { text: 'Not enough space on this device', note: 'Free up space, then try again.', progress: null, retry: true };
    default:
      return null;
  }
});
async function download() {
  starting.value = true;
  try {
    await downloads.download(book.data.value.id, { editionId: route.query.edition ? edition.value?.id : null });
  } catch {
    toast('Couldn’t start the download. Check your connection.');
  } finally {
    starting.value = false;
  }
}

// The action bar: the reading button, then (as they fit) the reading action, Download and
// Edit; the rest in the ⋮ with the book's own menu.
const primaryAction = computed(() => {
  if (!readLink.value) {
    return null;
  }
  return status.value === 'finished'
    ? { label: 'Read again', icon: IconRotateCcw, loading: busy.value === 'again', select: readAgain }
    : { label: status.value === 'in_progress' ? 'Continue reading' : 'Read', icon: IconBookOpen, to: readLink.value };
});
const pageActions = computed(() => {
  const list = [];
  if (status.value === 'finished') {
    list.push({ key: 'unread', label: 'Mark as unread', icon: IconUndo2, select: () => actions.open('unread', book.data.value.id, edition.value?.id) });
  } else if (status.value) {
    list.push({ key: 'finish', label: 'Mark as finished', icon: IconBookCheck, loading: busy.value === 'finish', select: finish });
  }
  if (downloads.supported && readLink.value && downloadAction.value) {
    list.push(downloadAction.value);
  }
  list.push({ key: 'edit', label: 'Edit', menuLabel: 'Edit metadata', icon: IconPencil, select: () => actions.open('edit', book.data.value.id, edition.value?.id) });
  return list;
});

// 'unread' | 'in_progress' | 'finished'; null until known (or when it couldn't load).
const status = computed(() => progress.data.value?.status ?? null);

// The place shown: this edition's, else (only another edition was read) the latest one.
const place = computed(() => {
  const positions = progress.data.value?.positions ?? [];
  const own = positions.find((p) => p.editionId === edition.value?.id);
  return own ?? positions[0] ?? null;
});

// "in the Collector's Edition" when the place is another edition's.
const placeEdition = computed(() => {
  if (!place.value || place.value.editionId === edition.value?.id) {
    return null;
  }
  const name = book.data.value.editions.find((e) => e.id === place.value.editionId)?.name ?? 'other';
  return /edition$/i.test(name) ? `in the ${name}` : `in the ${name} edition`;
});

// A comic: its place in the series under the title ("Vol. 3
// of Velvet Ronin", "Ch. 22 of Station 0068, Vol. 3", "A special of Velvet Ronin", then
// the series edition when it isn't Standard; none for a one-shot), previous / next in the
// same series edition, and its reading direction.
const comic = computed(() => book.data.value?.comic ?? null);
const comicLine = computed(() => {
  const c = comic.value;
  if (!c || c.seriesBookCount <= 1) {
    return null;
  }
  const lead =
    c.chapterNumber !== null ? `Ch. ${c.chapterNumber} of` : c.volumeNumber !== null ? `${numberLabel(c)} of` : 'A special of';
  const trail = [
    c.chapterNumber !== null && c.volumeNumber !== null ? `Vol. ${c.volumeNumber}` : null,
    c.seriesEditionName.toLowerCase() !== 'standard' ? `${c.seriesEditionName} edition` : null,
  ].filter(Boolean);
  return { lead, trail: trail.length ? `, ${trail.join(', ')}` : '' };
});
const comicDirection = computed(() => {
  const direction = comic.value?.readingDirection ?? comic.value?.seriesEditionReadingDirection;
  return direction ? directionNames[direction] : null;
});

const progressLine = computed(() => {
  if (status.value !== 'in_progress' || !place.value) {
    return null;
  }
  // A comic's page: "p. 118 of 190".
  const page = comic.value && edition.value?.pageCount ? `p. ${place.value.resourceIndex + 1} of ${edition.value.pageCount}` : null;
  const where = [percentText(place.value.totalProgression), placeEdition.value].filter(Boolean).join(' ');
  return [page, where, timeLeftText(place.value), lastReadText(place.value)].filter(Boolean).join(' · ');
});

const busy = ref(null);

async function act(kind, run) {
  busy.value = kind;
  try {
    progress.data.value = await run();
  } catch {
    // Unchanged on screen; trying again is the button itself.
  } finally {
    busy.value = null;
  }
}

const finish = () => act('finish', () => markFinished(book.data.value.id));

// Read again: the edition shown back to its start, then open it there.
async function readAgain() {
  await act('again', () => startBookOver(book.data.value.id, edition.value.id));
  if (status.value === 'in_progress') {
    router.push({ name: 'read', params: { bookId: book.data.value.id }, query: { edition: edition.value.id } });
  }
}

// A format's own Read: that file, in this edition.
function formatLink(file) {
  return readableFormats.includes(file.format)
    ? { name: 'read', params: { bookId: book.data.value.id }, query: { edition: edition.value.id, file: file.id } }
    : null;
}

// Add a file: the upload dialog, for this book, starting from the edition shown.
const session = useSessionStore();
const uploads = useUploadStore();
function addFile() {
  const data = book.data.value;
  const name = edition.value?.name;
  uploads.open({
    libraryId: data.libraryId,
    book: { id: data.id, title: data.title },
    edition: name && name.toLowerCase() !== 'standard' ? name : null,
  });
}

const authors = computed(() => book.data.value?.contributors.filter((c) => c.role === 'aut') ?? []);

// Everyone else by role, in the order roles first appear ("Translator: ..."). Roles without
// a name of their own share "Contributor", where a person with several of them is listed once.
const otherContributors = computed(() => {
  const roles = new Map();
  for (const person of book.data.value?.contributors ?? []) {
    if (person.role !== 'aut') {
      const label = roleNames[person.role] ?? 'Contributor';
      const people = roles.get(label) ?? [];
      if (!people.some((p) => p.id === person.id)) {
        roles.set(label, [...people, person]);
      }
    }
  }
  return [...roles.entries()];
});

// "Book 3 of", "Book 2.5 of", or just "Part of" with no position.
function seriesLead(entry) {
  return entry.position === null ? 'Part of' : `Book ${entry.position} of`;
}

const languageNames = new Intl.DisplayNames(undefined, { type: 'language' });
const language = computed(() => {
  const code = edition.value?.language;
  if (!code) {
    return null;
  }
  try {
    return languageNames.of(code) ?? code;
  } catch {
    return code;
  }
});

const formatNames = { epub: 'EPUB', azw3: 'AZW3', mobi: 'MOBI', pdf: 'PDF', cbz: 'CBZ' };

function size(bytes) {
  const mb = bytes / (1024 * 1024);
  return mb >= 1 ? `${mb.toFixed(1)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`;
}

const filterLink = (field, value) => ({ path: `/libraries/${book.data.value.libraryId}`, query: { [field]: value } });
</script>

<template>
  <Page>
    <LoadingState v-if="book.loading.value || progress.loading.value" kind="book" />
    <EmptyState v-else-if="book.notFound.value" title="This book isn’t here" message="It may have been removed, or it’s in a library you can’t see.">
      <template #action>
        <Button to="/libraries">See all libraries</Button>
      </template>
    </EmptyState>
    <ErrorState v-else-if="book.error.value" title="Couldn’t load this book" :error="book.error.value" :message="book.error.value.message" @retry="book.reload" />

    <!-- Side by side once the content area (not the window) is 44rem wide. -->
    <article v-else class="flex flex-col items-center gap-8 @book:flex-row @book:items-start @book:gap-14">
      <div class="w-44 shrink-0 @book:w-68">
        <BookCover
          :src="edition?.coverUrl"
          :width="edition?.coverWidth"
          :height="edition?.coverHeight"
          :title="book.data.value.title"
          :author="authors.map((a) => a.name).join(', ') || null"
          :downloaded="downloads.downloadedBooks.has(book.data.value.id)"
          eager
        />
      </div>

      <div class="flex w-full max-w-152 min-w-0 flex-col gap-8">
        <header class="flex flex-col gap-2">
          <h1 class="text-title">{{ book.data.value.title }}</h1>
          <p v-if="book.data.value.subtitle" class="text-subtitle">{{ book.data.value.subtitle }}</p>
          <p v-if="comicLine" class="text-subtitle">
            {{ comicLine.lead }} <TextLink :to="`/series/${comic.seriesId}`">{{ comic.seriesName }}</TextLink>{{ comicLine.trail }}
          </p>
          <p v-for="entry in book.data.value.series" :key="entry.id" class="text-subtitle">
            {{ seriesLead(entry) }} <TextLink :to="`/series/${entry.id}`">{{ entry.name }}</TextLink>
          </p>
          <p v-if="authors.length" class="text-reading"><Byline :people="authors" /></p>
        </header>

        <div class="flex flex-col gap-5">
          <!-- One line: the reading button, then Mark as finished, Download and Edit as long
               as they fit; the rest go into the ⋮ (on phones, all of them). -->
          <ActionBar :primary="primaryAction" :actions="pageActions">
            <template #menu>
              <BookMenuItems :book-id="book.data.value.id" :edition="edition" :edit="false" :status="status" page />
            </template>
          </ActionBar>

          <!-- Progress, once: not started shows nothing. -->
          <div v-if="status === 'finished'" class="flex max-w-120 flex-col gap-2">
            <ProgressBar finished label="Finished" />
            <p class="text-body">Finished {{ dateText(progress.data.value.finishedAt) }}</p>
            <p v-if="progress.data.value.startedAt" class="text-secondary">Started {{ dateText(progress.data.value.startedAt) }}</p>
          </div>
          <div v-else-if="progressLine" class="flex max-w-120 flex-col gap-2">
            <ProgressBar v-if="place.totalProgression !== null" :value="place.totalProgression" />
            <p class="text-body">{{ progressLine }}</p>
            <p v-if="progress.data.value.startedAt" class="text-secondary">Started {{ dateText(progress.data.value.startedAt) }}</p>
          </div>

          <!-- A download that isn't done yet, laid out like the progress above it. -->
          <div v-if="downloadLine" class="flex max-w-120 flex-col gap-2">
            <ProgressBar v-if="downloadLine.progress !== null" :value="downloadLine.progress" label="Downloaded so far" />
            <p class="text-body">{{ downloadLine.text }}</p>
            <p v-if="downloadLine.note" class="text-secondary">{{ downloadLine.note }}</p>
            <p class="flex flex-wrap gap-x-6 gap-y-2 text-body">
              <TextButton v-if="downloadLine.retry" @click="retryDownload">Try again</TextButton>
              <TextButton @click="cancelDownload">Cancel download</TextButton>
            </p>
          </div>
        </div>

        <!-- A comic's neighbours in its series edition. -->
        <nav v-if="comic?.previous || comic?.next" class="flex flex-wrap items-center justify-between gap-2" aria-label="In this series">
          <Button v-if="comic.previous" variant="ghost" :icon="IconChevronLeft" replace :to="`/books/${comic.previous.id}`">{{ numberLabel(comic.previous) }}</Button>
          <span v-else />
          <Button v-if="comic.next" variant="ghost" replace :to="`/books/${comic.next.id}`">{{ numberLabel(comic.next) }}<Icon :icon="IconChevronRight" /></Button>
        </nav>

        <div v-if="editionOptions.length > 1" class="w-full max-w-80">
          <Select :model-value="String(edition.id)" :options="editionOptions" prefix="Edition" label="Edition" @update:model-value="pickEdition" />
        </div>

        <p v-if="book.data.value.description" class="text-reading whitespace-pre-line">{{ book.data.value.description }}</p>

        <DetailList>
          <DetailItem v-for="[label, people] in otherContributors" :key="label" :label="label">
            <template v-for="(person, i) in people" :key="person.id">
              <template v-if="i > 0">, </template>
              <TextLink :to="`/authors/${person.id}`">{{ person.name }}</TextLink>
            </template>
          </DetailItem>
          <DetailItem label="Published" :value="edition?.publishedYear" />
          <DetailItem label="Publisher" :value="edition?.publisher" />
          <DetailItem v-if="book.data.value.genres.length" label="Genres">
            <template v-for="(genre, i) in book.data.value.genres" :key="genre">
              <template v-if="i > 0">, </template>
              <TextLink :to="filterLink('genre', genre)">{{ genre }}</TextLink>
            </template>
          </DetailItem>
          <DetailItem v-if="book.data.value.tags.length" label="Tags">
            <template v-for="(tag, i) in book.data.value.tags" :key="tag">
              <template v-if="i > 0">, </template>
              <TextLink :to="filterLink('tag', tag)">{{ tag }}</TextLink>
            </template>
          </DetailItem>
          <DetailItem label="Reading" :value="comicDirection" />
          <DetailItem label="Language" :value="language" />
          <DetailItem label="Pages" :value="edition?.pageCount?.toLocaleString()" />
          <DetailItem label="ISBN" :value="edition?.isbn" />
        </DetailList>

        <Section v-if="edition?.files.length" title="Formats">
          <ul class="flex flex-col gap-3">
            <!-- The buttons drop under the format when they don't fit beside it. -->
            <li v-for="file in edition.files" :key="file.id" class="flex flex-wrap items-center justify-between gap-x-4 gap-y-2">
              <div class="flex min-w-0 items-baseline gap-3">
                <span class="text-label">{{ formatNames[file.format] ?? file.format.toUpperCase() }}</span>
                <span class="text-secondary text-nowrap">{{ file.missing ? 'Missing from disk' : size(file.sizeBytes) }}</span>
              </div>
              <div v-if="!file.missing" class="flex shrink-0 items-center gap-2">
                <Button v-if="formatLink(file)" :icon="IconBookOpen" :to="formatLink(file)">Read</Button>
                <Button
                  :icon="IconHardDriveDownload"
                  :href="fileDownloadUrl(book.data.value.id, file.id)"
                  download
                  :aria-label="`Save a copy of the ${formatNames[file.format] ?? file.format.toUpperCase()}`"
                >
                  Save a copy
                </Button>
              </div>
            </li>
          </ul>
          <!-- Another format or edition of this book, for users who may upload. -->
          <div v-if="session.canUpload">
            <Button variant="ghost" :icon="IconPlus" @click="addFile">Add a file</Button>
          </div>
        </Section>
      </div>
    </article>
  </Page>
</template>
