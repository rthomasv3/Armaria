<script setup>
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { getBook } from '@/api/books.js';
import { ApiError } from '@/api/client.js';
import { numberLabel } from '@/api/comics.js';
import { getProgress } from '@/api/progress.js';
import BookReader from '@/components/reader/BookReader.vue';
import { names, useLiveHints } from '@/composables/useLiveHints.js';
import { usePageTitle } from '@/composables/usePageTitle.js';
import { bookFile, comicFile, isComicFile, pdfFile, readChoice } from '@/reader/bookFile.js';
import { prepareFont } from '@/reader/readingFonts.js';
import { useDownloadsStore } from '@/stores/downloads.js';
import { useReadingSettingsStore } from '@/stores/readingSettings.js';
import { useSessionStore } from '@/stores/session.js';
import Button from '@/ui/Button.vue';
import EmptyState from '@/ui/EmptyState.vue';
import ErrorState from '@/ui/ErrorState.vue';
import Spinner from '@/ui/Spinner.vue';

// The reader (/books/:bookId/read), outside the app shell. Which edition and file open:
//   ?edition= (the book page's edition switcher) and ?file= (a format's own Read), else
//   the edition read most recently (Continue reading), else the first; within it the
//   file last read, else the best format the browser can show (EPUB > AZW3 > MOBI > CBZ > PDF).
// A PDF isn't downloaded first: pdf.js reads it by range, so its first page draws at once;
// a comic only needs its page list (its pages come one at a time).
// A comic's title is its series and number ("Berserk · Vol. 3"); a Special or a one-shot
// keeps its own.
// The book, its progress and the file are all loaded before the reader starts, so it
// opens at the server's place and nothing is written until that's known.
// A downloaded book doesn't wait long for that: when the server hasn't answered within
// `downloadedWait` (or is already known not to be answering), it opens from the device as
// it does offline, at the place kept with it; what's read then goes to the progress queue.
const downloadedWait = 3000;
const route = useRoute();
const router = useRouter();
const downloads = useDownloadsStore();
const readingSettings = useReadingSettingsStore();
const session = useSessionStore();

const book = ref(null);
const progress = ref(null);
const source = ref(null);
const failed = ref(null);
const nothing = ref(false);
const percent = ref(null);
const retrying = ref(false);
// Opening has taken a moment with nothing else to show yet: a spinner, never a blank screen.
const slow = ref(false);

usePageTitle(() => book.value?.title);

const title = computed(() => {
  const comic = book.value?.comic;
  const number = comic && comic.seriesBookCount > 1 ? numberLabel(comic) : null;
  return number ? `${comic.seriesName} · ${number}` : book.value?.title;
});

// Offline, the downloaded file (whatever the query asks for): the only one there is.
const pinned = ref(null);
const choice = computed(() =>
  readChoice(book.value, progress.value, pinned.value ?? { editionId: route.query.edition, fileId: route.query.file }),
);

let loading = 0;
// Large files show how much has arrived once loading takes a moment (never a blank
// screen); small ones open before it would show.
let percentTimer = 0;
let slowTimer = 0;

// The download of this book that can stand in for the server's answer: the one the address
// asks for, or any when it asks for none.
function downloadFor(bookId) {
  const record = downloads.forBook(bookId);
  const wanted = (asked, has) => !asked || String(asked) === String(has);
  return record?.state === 'done' && wanted(route.query.edition, record.editionId) && wanted(route.query.file, record.fileId) ? record : null;
}

// `promise`, or an unreachable error once `ms` have passed without it.
function within(promise, ms) {
  let timer = 0;
  const late = new Promise((resolve, reject) => {
    timer = setTimeout(() => reject(new ApiError(0, 'unreachable', 'The server took too long to answer.')), ms);
  });
  return Promise.race([promise, late]).finally(() => clearTimeout(timer));
}

async function load() {
  const run = ++loading;
  failed.value = null;
  nothing.value = false;
  source.value = null;
  percent.value = null;
  slow.value = false;
  clearTimeout(slowTimer);
  slowTimer = setTimeout(() => (slow.value = true), 400);
  try {
    let loadedBook;
    let loadedProgress;
    pinned.value = null;
    try {
      const asked = Promise.all([getBook(route.params.bookId), getProgress(route.params.bookId)]);
      // Left behind when the wait ends first: its failure is nobody's to handle.
      asked.catch(() => {});
      await downloads.whenReady();
      [loadedBook, loadedProgress] = downloadFor(route.params.bookId) ? await within(asked, session.offline ? 0 : downloadedWait) : await asked;
    } catch (error) {
      // Offline, the server down, or not answering: a downloaded book opens from what was
      // kept with it.
      await downloads.whenReady();
      const record = downloads.forBook(route.params.bookId);
      if (!error.unreachable || record?.state !== 'done') {
        throw error;
      }
      loadedBook = record.details;
      loadedProgress = record.progress;
      pinned.value = { editionId: record.editionId, fileId: record.fileId };
    }
    if (run !== loading) {
      return;
    }
    book.value = loadedBook;
    progress.value = loadedProgress;
    if (!pinned.value) {
      // Opened online: what a download of this book keeps for offline is brought up to date.
      const record = downloads.forBook(loadedBook.id);
      if (record) {
        downloads.remember(record.fileId, { details: loadedBook, progress: loadedProgress });
      }
    }
    if (!choice.value) {
      nothing.value = true;
      return;
    }
    if (isComicFile(choice.value.file)) {
      const comic = await comicFile(book.value.id, choice.value.file);
      if (run === loading) {
        source.value = comic;
      }
      return;
    }
    if (choice.value.file.format === 'pdf') {
      const pdf = await pdfFile(book.value.id, choice.value.file);
      if (run === loading) {
        source.value = pdf;
      }
      return;
    }
    let arrived = 0;
    percentTimer = setTimeout(() => (percent.value = arrived), 400);
    // The reading font, fetched alongside so the book opens in it (offline too).
    readingSettings.load();
    const [file] = await Promise.all([
      bookFile(book.value.id, choice.value.file, (fraction) => {
        arrived = fraction;
        if (percent.value !== null) {
          percent.value = fraction;
        }
      }),
      prepareFont(readingSettings.settings.font),
    ]);
    if (run === loading) {
      source.value = file;
    }
  } catch (error) {
    if (run === loading) {
      failed.value = error;
    }
  } finally {
    clearTimeout(percentTimer);
    if (run === loading) {
      clearTimeout(slowTimer);
    }
  }
}

// The open book or file stopped being there (the server refused a part of a PDF, or a place
// save as not found): opened again from the start, which ends on "This book isn’t here" when the book is
// gone, and on the file as it is now when it was replaced. Refused again soon after, it
// stays closed on the server's answer, so a server that keeps refusing isn't asked in a loop.
const reopenGap = 60000;
let reopenedAt = 0;
function reopen(error) {
  if (Date.now() - reopenedAt < reopenGap) {
    loading++;
    source.value = null;
    failed.value = error;
    return;
  }
  reopenedAt = Date.now();
  load();
}

async function retry() {
  retrying.value = true;
  await load();
  retrying.value = false;
}

watch(() => [route.params.bookId, route.query.edition, route.query.file], load, { immediate: true });

// The book was removed, or it's in a library this user no longer sees, while it's open:
// the reader closes on the same message as opening one that isn't there. Asked when a
// hint says it was removed, that a library changed (removing one names no books) or that
// anything may have changed; a server that doesn't answer changes nothing.
useLiveHints(async (hint) => {
  const id = route.params.bookId;
  if (source.value && (hint.type === 'libraries' || hint.type === 'reconnected' || (hint.type === 'books' && names(hint.removed, [id])))) {
    const run = loading;
    try {
      await getBook(id);
    } catch (error) {
      if (error.status === 404 && run === loading) {
        loading++;
        source.value = null;
        book.value = null;
        failed.value = error;
      }
    }
  }
});
onBeforeUnmount(() => {
  loading++;
  clearTimeout(percentTimer);
  clearTimeout(slowTimer);
});

// Back to where the reader was opened (usually the book page or Home); opened from a
// link or a new tab, to the book page.
function close() {
  if (window.history.state?.back) {
    router.back();
  } else {
    router.replace({ name: 'book', params: { bookId: route.params.bookId } });
  }
}
</script>

<template>
  <BookReader
    v-if="source"
    :key="`${choice.edition.id}-${choice.file.id}`"
    :book-id="book.id"
    :title="title"
    :edition-id="choice.edition.id"
    :file="choice.file"
    :source="source"
    :progress="progress"
    @close="close"
    @gone="reopen"
  />
  <main v-else class="grid min-h-dvh place-items-center bg-surface p-6">
    <EmptyState
      v-if="failed?.status === 404"
      title="This book isn’t here"
      message="It may have been removed, or it’s in a library you can’t see."
    >
      <template #action>
        <Button @click="close">Back</Button>
      </template>
    </EmptyState>
    <ErrorState v-else-if="failed" title="Couldn’t open this book" :error="failed" :message="failed.message" :retrying="retrying" @retry="retry" />
    <EmptyState v-else-if="nothing" title="Nothing to read here yet" message="This book has no EPUB, AZW3, MOBI, CBZ or PDF file to open.">
      <template #action>
        <Button @click="close">Back</Button>
      </template>
    </EmptyState>
    <div v-else-if="percent !== null" class="flex w-56 flex-col items-center gap-3" role="status">
      <p class="text-secondary">Loading the book… {{ Math.round(percent * 100) }}%</p>
      <div class="h-1 w-full overflow-hidden rounded-full bg-track">
        <div class="h-full rounded-full bg-accent" :style="{ width: `${percent * 100}%` }" />
      </div>
    </div>
    <Spinner v-else-if="slow" />
  </main>
</template>
