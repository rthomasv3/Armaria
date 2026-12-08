<script setup>
import IconBookCheck from '~icons/lucide/book-check';
import IconDownload from '~icons/lucide/download';
import IconImage from '~icons/lucide/image';
import IconPencil from '~icons/lucide/pencil';
import IconRefreshCw from '~icons/lucide/refresh-cw';
import IconRotateCcw from '~icons/lucide/rotate-ccw';
import IconScanSearch from '~icons/lucide/scan-search';
import IconTrash2 from '~icons/lucide/trash-2';
import IconUndo2 from '~icons/lucide/undo-2';
import IconX from '~icons/lucide/x';
import { computed } from 'vue';
import { useBookActionsStore } from '@/stores/bookActions.js';
import { useDownloadsStore } from '@/stores/downloads.js';
import MenuItem from '@/ui/MenuItem.vue';
import MenuSeparator from '@/ui/MenuSeparator.vue';
import { toast } from '@/ui/toast.js';
import { canRefresh } from './editing.js';
import { hasPlace, markFinished, startBookOver } from './reading.js';

// A book's menu items (a card's ⋮ and long-press menu, the book page's ⋮). On the book
// page `edition` is the one shown: Edit has its own button there (`edit` false), and
// Refresh is left out when there's nothing to refresh from. A card doesn't know its
// editions, so it always offers Refresh; the dialog explains when there's nothing to fetch.
//
// Reading items come first, only the ones that fit the book's `status` (none without one):
//   card       not started: Mark as finished; in progress: Mark as finished, Start Over,
//              Mark as unread; finished: Start Over, Mark as unread
//   book page  (`page`) in progress: Start Over, Mark as unread; the rest are its buttons
// A card's toast confirms each, since the change may not be in view (the book page shows
// its own progress). After them a card offers Download, Cancel download or Remove download
// (the book page has its own button); `download` false leaves it out (the Downloads page
// has its own Remove download).
const props = defineProps({
  bookId: { type: [String, Number], required: true },
  edition: { type: Object, default: null },
  edit: { type: Boolean, default: true },
  // 'unread' | 'in_progress' | 'finished'
  status: { type: String, default: null },
  page: { type: Boolean, default: false },
  download: { type: Boolean, default: true },
});

const actions = useBookActionsStore();
const open = (kind) => actions.open(kind, props.bookId, props.edition?.id ?? null);

const showFinish = () => !props.page && (props.status === 'unread' || props.status === 'in_progress');
const showStartOver = () => (props.page ? props.status === 'in_progress' : hasPlace(props.status));
const showUnread = () => (props.page ? props.status === 'in_progress' : hasPlace(props.status));

const downloads = useDownloadsStore();
const downloadRecord = computed(() => downloads.forBook(props.bookId));
const showDownload = computed(() => downloads.supported && props.download && !props.page);
const showReading = () => props.status && (showFinish() || showStartOver() || showUnread());

async function startDownload() {
  try {
    await downloads.download(props.bookId);
    toast('Downloading');
  } catch {
    toast('Couldn’t start the download. Check your connection.');
  }
}

// Errors stay quiet here (toasts are for success); the bar and rows show what happened.
async function finish() {
  try {
    await markFinished(props.bookId);
    toast('Marked as finished');
  } catch {
    // Unchanged on screen.
  }
}

async function startOver() {
  try {
    await startBookOver(props.bookId, props.edition?.id ?? null);
    if (!props.page) {
      toast('Started over');
    }
  } catch {
    // Unchanged on screen.
  }
}
</script>

<template>
  <template v-if="showReading()">
    <MenuItem v-if="showFinish()" :icon="IconBookCheck" @select="finish">Mark as finished</MenuItem>
    <MenuItem v-if="showStartOver()" :icon="IconRotateCcw" @select="startOver">Start over</MenuItem>
    <MenuItem v-if="showUnread()" :icon="IconUndo2" @select="open('unread')">Mark as unread</MenuItem>
  </template>
  <template v-if="showDownload">
    <MenuItem v-if="!downloadRecord" :icon="IconDownload" @select="startDownload">Download</MenuItem>
    <MenuItem v-else-if="downloadRecord.state === 'done'" :icon="IconTrash2" @select="downloads.remove(downloadRecord.fileId)">Remove download</MenuItem>
    <MenuItem v-else :icon="IconX" @select="downloads.remove(downloadRecord.fileId)">Cancel download</MenuItem>
  </template>
  <MenuSeparator v-if="showReading() || showDownload" />
  <MenuItem v-if="edit" :icon="IconPencil" @select="open('edit')">Edit metadata</MenuItem>
  <MenuItem :icon="IconScanSearch" @select="open('identify')">Identify</MenuItem>
  <MenuItem :icon="IconImage" @select="open('cover')">Change cover</MenuItem>
  <MenuItem v-if="!edition || canRefresh(edition)" :icon="IconRefreshCw" @select="open('refresh')">Refresh metadata</MenuItem>
</template>
