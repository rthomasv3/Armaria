<script setup>
import { onBeforeUnmount, onMounted, ref } from 'vue';
import IconEllipsisVertical from '~icons/lucide/ellipsis-vertical';
import IconFolderSync from '~icons/lucide/folder-sync';
import IconLibrary from '~icons/lucide/library';
import IconPencil from '~icons/lucide/pencil';
import IconPlus from '~icons/lucide/plus';
import IconTrash from '~icons/lucide/trash-2';
import { getLibrary, getScanStatus, listLibraries, startScan } from '@/api/libraries.js';
import ForceScanDialog from '@/components/settings/ForceScanDialog.vue';
import LibraryDialog from '@/components/settings/LibraryDialog.vue';
import RemoveLibraryDialog from '@/components/settings/RemoveLibraryDialog.vue';
import { useLibrariesStore } from '@/stores/libraries.js';
import { useLiveStore } from '@/stores/live.js';
import Button from '@/ui/Button.vue';
import EmptyState from '@/ui/EmptyState.vue';
import ErrorState from '@/ui/ErrorState.vue';
import IconButton from '@/ui/IconButton.vue';
import LoadingState from '@/ui/LoadingState.vue';
import Menu from '@/ui/Menu.vue';
import MenuItem from '@/ui/MenuItem.vue';

// Settings -> Libraries (admins): each library with its folder, how its scans went and
// how changes are noticed; Scan, Force scan (in the menu, after a confirmation), Edit and
// Remove; Add library. Scan states arrive as live-updates hints, so nothing polls: a hint
// refetches that library's status, a finished scan the list's book counts, and a libraries
// hint (another admin, another tab) or a reconnect everything.
const libraries = ref(null); // [{ id, name, type, bookCount, rootPath, scan }]
const loading = ref(true);
const error = ref(null);
const adding = ref(false);
const editing = ref(null);
const removing = ref(null);
const forcing = ref(null);
const navLibraries = useLibrariesStore();
const live = useLiveStore();

async function load() {
  error.value = null;
  try {
    const list = await listLibraries();
    libraries.value = await Promise.all(
      list.map(async (library) => {
        const [details, scan] = await Promise.all([getLibrary(library.id), getScanStatus(library.id)]);
        return { ...library, rootPath: details.rootPath, scan };
      }),
    );
  } catch (e) {
    error.value = e;
  } finally {
    loading.value = false;
  }
}

async function refreshScan(id) {
  const library = libraries.value?.find((l) => l.id === id);
  if (!library) {
    return;
  }
  try {
    const scan = await getScanStatus(id);
    const finished = library.scan.state !== 'idle' && scan.state === 'idle';
    library.scan = scan;
    if (finished) {
      // The scan may have added or removed books.
      const counts = await listLibraries();
      library.bookCount = counts.find((l) => l.id === id)?.bookCount ?? library.bookCount;
    }
  } catch {
    // The next hint or visit catches up.
  }
}

let stopListening = null;
onMounted(() => {
  load();
  stopListening = live.subscribe((hint) => {
    if (hint.type === 'scan') {
      refreshScan(hint.libraryId);
    } else if (hint.type === 'libraries' || hint.type === 'reconnected') {
      load();
    }
  });
});
onBeforeUnmount(() => stopListening?.());

async function scan(library) {
  try {
    library.scan = await startScan(library.id);
  } catch (e) {
    error.value = e;
  }
}

// Added, edited or removed: the list here and the navigation's (Library / Libraries).
function changed() {
  load();
  navLibraries.load().catch(() => {});
}

const countNames = [
  ['added', 'added'],
  ['changed', 'changed'],
  ['moved', 'moved'],
  ['regrouped', 'regrouped'],
  ['nowMissing', 'now missing'],
  ['returned', 'back'],
  ['removedBooks', 'books removed'],
  ['removedMissing', 'missing files removed'],
  ['problems', 'couldn’t be read'],
];

const skipped = {
  'root-missing': 'Skipped: the folder isn’t there (is the share mounted?). Nothing was marked missing.',
  'root-empty': 'Skipped: the folder is empty (is the share mounted?). Nothing was marked missing. If it’s meant to be empty, use Force scan.',
  'listing-failed': 'Skipped: a folder couldn’t be listed. Nothing was marked missing.',
  cancelled: 'The last scan stopped when the server shut down.',
  error: 'The last scan failed. The log has the details.',
};

const relative = new Intl.RelativeTimeFormat(undefined, { numeric: 'auto' });
function ago(ms) {
  const minutes = Math.round((ms - Date.now()) / 60000);
  if (Math.abs(minutes) < 1) {
    return 'just now';
  }
  if (Math.abs(minutes) < 60) {
    return relative.format(minutes, 'minute');
  }
  const hours = Math.round(minutes / 60);
  return Math.abs(hours) < 24 ? relative.format(hours, 'hour') : relative.format(Math.round(hours / 24), 'day');
}

function scanLine(library) {
  const { state, lastScan } = library.scan;
  if (state === 'scanning') {
    return 'Scanning…';
  }
  if (state === 'queued') {
    return 'Waiting to scan';
  }
  if (!lastScan) {
    return 'Not scanned since the server started';
  }
  if (lastScan.result !== 'complete') {
    return skipped[lastScan.result] ?? 'The last scan didn’t finish.';
  }
  const counts = countNames.filter(([key]) => lastScan[key] > 0).map(([key, name]) => `${lastScan[key].toLocaleString()} ${name}`);
  return `Last scanned ${ago(lastScan.finishedAt)}: ${counts.length ? counts.join(', ') : 'no changes'}`;
}

// "10,000 books"; only a Comics library names its type ("Comics, 12 books").
function summary(library) {
  const count = `${library.bookCount.toLocaleString()} ${library.bookCount === 1 ? 'book' : 'books'}`;
  return library.type === 'comics' ? `Comics, ${count}` : count;
}
</script>

<template>
  <div class="flex flex-col gap-6">
    <div>
      <Button variant="primary" :icon="IconPlus" @click="adding = true">Add library</Button>
    </div>

    <LoadingState v-if="loading" kind="lines" :count="6" />
    <ErrorState v-else-if="error && !libraries" title="Couldn’t load the libraries" :error="error" :message="error.message" @retry="load" />
    <EmptyState v-else-if="libraries.length === 0" :icon="IconLibrary" title="No libraries yet" message="Add a library to start browsing your books." />
    <ul v-else class="flex flex-col divide-y divide-seam">
      <li v-for="library in libraries" :key="library.id" class="flex flex-wrap items-start gap-x-6 gap-y-3 py-5 first:pt-0">
        <div class="flex min-w-0 flex-1 basis-64 flex-col gap-1">
          <p class="flex flex-wrap items-baseline gap-x-3">
            <span class="text-label">{{ library.name }}</span>
            <span class="text-secondary">{{ summary(library) }}</span>
          </p>
          <p class="text-body break-words">{{ library.rootPath }}</p>
          <p class="text-body" :class="library.scan.state === 'idle' ? 'text-on-surface-muted' : 'text-accent'" aria-live="polite">
            {{ scanLine(library) }}
          </p>
        </div>
        <div class="flex items-center gap-2">
          <Button
            :disabled="library.scan.state !== 'idle'"
            :loading="library.scan.state === 'scanning'"
            @click="scan(library)"
          >
            Scan
          </Button>
          <Menu>
            <template #trigger>
              <IconButton :icon="IconEllipsisVertical" :label="`More for ${library.name}`" variant="secondary" />
            </template>
            <MenuItem :icon="IconFolderSync" :disabled="library.scan.state !== 'idle'" @select="forcing = library">Force scan</MenuItem>
            <MenuItem :icon="IconPencil" @select="editing = library">Edit</MenuItem>
            <MenuItem :icon="IconTrash" danger @select="removing = library">Remove</MenuItem>
          </Menu>
        </div>
      </li>
    </ul>

    <LibraryDialog v-model:open="adding" @saved="changed" />
    <LibraryDialog
      :open="editing !== null"
      :library="editing"
      @update:open="(open) => !open && (editing = null)"
      @saved="changed"
    />
    <ForceScanDialog
      v-if="forcing"
      :open="forcing !== null"
      :library="forcing"
      @update:open="(open) => !open && (forcing = null)"
      @started="(scan) => (forcing.scan = scan)"
    />
    <RemoveLibraryDialog
      v-if="removing"
      :open="removing !== null"
      :library="removing"
      @update:open="(open) => !open && (removing = null)"
      @removed="changed"
    />
  </div>
</template>
