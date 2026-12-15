<script setup>
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import IconDownload from '~icons/lucide/download';
import IconEllipsisVertical from '~icons/lucide/ellipsis-vertical';
import IconRotateCcw from '~icons/lucide/rotate-ccw';
import IconShieldAlert from '~icons/lucide/shield-alert';
import IconTrash2 from '~icons/lucide/trash-2';
import IconX from '~icons/lucide/x';
import BookMenuItems from '@/components/books/BookMenuItems.vue';
import { coverBar } from '@/components/books/reading.js';
import { useLiveHints } from '@/composables/useLiveHints.js';
import { roughSizeText, sizeText } from '@/offline/sizes.js';
import { platform } from '@/platform/index.js';
import { useDownloadsStore } from '@/stores/downloads.js';
import { useSessionStore } from '@/stores/session.js';
import { bookGridClasses } from '@/ui/book.js';
import BookCard from '@/ui/BookCard.vue';
import Button from '@/ui/Button.vue';
import DownloadList from '@/ui/DownloadList.vue';
import DownloadRow from '@/ui/DownloadRow.vue';
import EmptyState from '@/ui/EmptyState.vue';
import IconButton from '@/ui/IconButton.vue';
import Menu from '@/ui/Menu.vue';
import MenuItem from '@/ui/MenuItem.vue';
import MenuSeparator from '@/ui/MenuSeparator.vue';
import Notice from '@/ui/Notice.vue';
import Page from '@/ui/Page.vue';
import PageHeader from '@/ui/PageHeader.vue';
import { online } from '@/ui/online.js';

// The books downloaded to this device: the ones still downloading
// or waiting as rows at the top, then a cover grid, most recently read first (the unread
// by title). The install notice is part of the header: plain text under the title. It
// works with no connection: everything shown comes from what each download kept (its card,
// its cover, its progress), brought up to date from the server whenever it answers. Offline a card
// opens the reader, since the book page needs the server.
const downloads = useDownloadsStore();
const session = useSessionStore();

const offline = computed(() => session.offline || !online.value);
// The device's records are read as the app starts: until they have been, an empty list
// isn't "No downloads yet".
const read = ref(false);
downloads.whenReady().then(() => (read.value = true));
const busy = computed(() =>
  downloads.list.filter((r) => r.state !== 'done').sort((a, b) => a.queuedAt - b.queuedAt),
);
// Read ones first, most recently read first; the rest by title (a series stays in order).
const lastRead = (record) => record.progress?.positions?.[0]?.readAt ?? 0;
const titleOf = (record) => record.summary?.title ?? record.details?.title ?? '';
const done = computed(() =>
  downloads.list
    .filter((r) => r.state === 'done')
    .sort((a, b) => lastRead(b) - lastRead(a) || titleOf(a).localeCompare(titleOf(b), undefined, { numeric: true })),
);

// Covers come from the downloads themselves, so they show offline.
const coverUrls = new Map();
function cover(record) {
  const summary = record.summary;
  if (!record.cover) {
    return summary?.coverUrl ? { src: summary.coverUrl, width: summary.coverWidth, height: summary.coverHeight } : null;
  }
  if (!coverUrls.has(record.key) || coverUrls.get(record.key).blob !== record.cover) {
    coverUrls.set(record.key, { blob: record.cover, url: URL.createObjectURL(record.cover) });
  }
  return { src: coverUrls.get(record.key).url, width: summary?.coverWidth, height: summary?.coverHeight };
}
onBeforeUnmount(() => coverUrls.forEach(({ url }) => URL.revokeObjectURL(url)));

function bookOf(record) {
  const summary = record.summary;
  return {
    title: summary?.title ?? record.details?.title ?? 'Untitled',
    author: summary?.authors?.join(', ') || null,
    bar: summary ? coverBar(summary) : {},
    status: summary?.status ?? null,
  };
}

function rowDetail(record) {
  switch (downloads.buttonState(record)) {
    case 'waiting':
      return 'Waiting';
    case 'paused':
      return 'Paused: no connection';
    case 'failed':
      return 'Download failed';
    case 'space':
      return 'Not enough space on this device';
    default: {
      const percent = record.size ? Math.floor((record.received / record.size) * 100) : 0;
      return record.size ? `${percent}% · ${sizeText(record.received)} of ${sizeText(record.size)}` : `${percent}%`;
    }
  }
}

function rowProgress(record) {
  const state = downloads.buttonState(record);
  if (state === 'failed' || state === 'space') {
    return null;
  }
  return downloads.progressOf(record);
}

// "4 books · 1.2 GB of ~40 GB"
const usage = ref(null);
async function measure() {
  usage.value = await downloads.usage();
}
const meta = computed(() => {
  const count = done.value.length;
  if (!count) {
    return null;
  }
  const books = `${count.toLocaleString()} ${count === 1 ? 'book' : 'books'}`;
  if (!usage.value) {
    return books;
  }
  const quota = usage.value.quota ? ` of ${roughSizeText(usage.value.quota)}` : '';
  return `${books} · ${sizeText(usage.value.bytes)}${quota}`;
});
watch(() => done.value.length, measure);

// Browsers can clear a website's downloads; installed apps (and persistent storage) are safe.
const unsafe = ref(false);
async function checkSafety() {
  const installed = matchMedia('(display-mode: standalone)').matches;
  unsafe.value = downloads.supported && !installed && !(await platform.storage.persisted());
}

async function refresh() {
  if (!offline.value) {
    await downloads.refreshCards().catch(() => {});
  }
}

onMounted(() => {
  measure();
  checkSafety();
  refresh();
});
watch(offline, (now) => !now && refresh());
useLiveHints((hint) => {
  if (hint.type === 'reconnected' || hint.type === 'progress' || hint.type === 'books') {
    refresh();
  }
});
</script>

<template>
  <Page>
    <div class="flex flex-col gap-3">
      <PageHeader title="Downloads">
        <template v-if="meta" #meta>{{ meta }}</template>
      </PageHeader>
      <Notice v-if="unsafe" title="Install Armaria to keep your downloads" :icon="IconShieldAlert">
        Browsers can clear downloads from websites that aren’t installed. Use your browser’s Install option, or on
        iPhone, Share → Add to Home Screen.
      </Notice>
    </div>

    <EmptyState
      v-if="!downloads.supported"
      :icon="IconDownload"
      title="Downloads aren’t available in this browser"
      message="Use a current Chrome, Edge or Firefox, or Safari 26 or later, to keep books for reading offline."
    />

    <template v-else>
      <DownloadList v-if="busy.length">
        <DownloadRow v-for="record in busy" :key="record.key" :title="bookOf(record).title" :detail="rowDetail(record)" :progress="rowProgress(record)">
          <template #actions>
            <Button v-if="record.state === 'failed'" size="sm" :icon="IconRotateCcw" @click="downloads.retry(record.fileId)">Retry</Button>
            <Menu>
              <template #trigger><IconButton :icon="IconEllipsisVertical" label="More" /></template>
              <MenuItem :icon="IconX" @select="downloads.remove(record.fileId)">Cancel download</MenuItem>
            </Menu>
          </template>
        </DownloadRow>
      </DownloadList>

      <div v-if="done.length" :class="bookGridClasses">
        <BookCard
          v-for="record in done"
          :key="record.key"
          :to="offline ? `/books/${record.bookId}/read` : `/books/${record.bookId}`"
          :title="bookOf(record).title"
          :author="bookOf(record).author"
          :cover="cover(record)"
          v-bind="bookOf(record).bar"
        >
          <template #menu>
            <MenuItem :icon="IconTrash2" @select="downloads.remove(record.fileId)">Remove download</MenuItem>
            <MenuSeparator />
            <BookMenuItems :book-id="record.bookId" :status="bookOf(record).status" :download="false" />
          </template>
        </BookCard>
      </div>

      <EmptyState
        v-if="read && !done.length && !busy.length"
        :icon="IconDownload"
        title="No downloads yet"
        message="Download a book from its page or card menu to read it offline."
      />
    </template>
  </Page>
</template>
