<script setup>
import { computed, onMounted, ref, shallowRef, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import IconChevronLeft from '~icons/lucide/chevron-left';
import IconChevronRight from '~icons/lucide/chevron-right';
import IconDownload from '~icons/lucide/download';
import IconRefreshCw from '~icons/lucide/refresh-cw';
import IconScrollText from '~icons/lucide/scroll-text';
import IconSearch from '~icons/lucide/search';
import IconSearchX from '~icons/lucide/search-x';
import { getLogFile, listLogFiles } from '@/api/logs.js';
import Button from '@/ui/Button.vue';
import EmptyState from '@/ui/EmptyState.vue';
import ErrorState from '@/ui/ErrorState.vue';
import IconButton from '@/ui/IconButton.vue';
import Highlight from '@/ui/Highlight.vue';
import LoadingState from '@/ui/LoadingState.vue';
import Select from '@/ui/Select.vue';
import TextInput from '@/ui/TextInput.vue';

// Settings -> Logs (admins): one day's log, newest entries first, with a search that
// keeps the entries containing the text (a stack trace stays with its entry). Searching
// "unsupported", "DRM" or "missing" lists the files a scan couldn't import. The day is in
// the URL (?day=2026-11-29); the search isn't. No live updates for logs: Refresh reloads.
const route = useRoute();
const router = useRouter();

const files = ref(null); // [{ name, day, sizeBytes }]
const text = ref(null);
const loading = ref(true);
const loadingText = ref(false);
const error = ref(null);
const query = ref('');

const dayOf = (name) => /(\d{4}-\d{2}-\d{2})/.exec(name)?.[1] ?? name;

// "Today, Nov 29", "Yesterday, Nov 28", "Wed, Nov 26" (the year too when it isn't this one).
function dayLabel(day) {
  const [y, m, d] = day.split('-').map(Number);
  const date = new Date(y, m - 1, d);
  const today = new Date();
  today.setHours(0, 0, 0, 0);
  const daysAgo = Math.round((today - date) / 86400000);
  const short = date.toLocaleDateString(undefined, { month: 'short', day: 'numeric', ...(y === today.getFullYear() ? {} : { year: 'numeric' }) });
  if (daysAgo === 0) {
    return `Today, ${short}`;
  }
  if (daysAgo === 1) {
    return `Yesterday, ${short}`;
  }
  return `${date.toLocaleDateString(undefined, { weekday: 'short' })}, ${short}`;
}

const dayOptions = computed(() => (files.value ?? []).map((f) => ({ value: f.day, label: dayLabel(f.day) })));
const file = computed(() => files.value?.find((f) => f.day === route.query.day) ?? files.value?.[0] ?? null);

async function loadFiles() {
  loading.value = true;
  error.value = null;
  try {
    files.value = (await listLogFiles()).map((f) => ({ ...f, day: dayOf(f.name) }));
  } catch (e) {
    error.value = e;
  } finally {
    loading.value = false;
  }
}

async function loadText() {
  if (!file.value) {
    text.value = null;
    return;
  }
  loadingText.value = true;
  error.value = null;
  try {
    text.value = await getLogFile(file.value.name);
  } catch (e) {
    error.value = e;
  } finally {
    loadingText.value = false;
  }
}

onMounted(async () => {
  await loadFiles();
  await loadText();
});
watch(() => file.value?.name, loadText);

// The files are newest first: ‹ steps to the older log, › to the newer one.
const index = computed(() => (files.value && file.value ? files.value.indexOf(file.value) : -1));
const older = computed(() => files.value?.[index.value + 1] ?? null);
const newer = computed(() => (index.value > 0 ? files.value[index.value - 1] : null));

function pickDay(day) {
  router.replace({ query: { ...route.query, day: day === files.value[0]?.day ? undefined : day } });
}

async function refresh() {
  await loadFiles();
  await loadText();
}

// Entries start with "[timestamp] [level]"; lines that don't (a stack trace) belong to
// the entry above. Newest first. The day is already picked, so an entry shows only its
// time ("13:42:26 [info]"); the full timestamp is its tooltip, and search sees it all.
const entryStart = /^\[\d{4}-\d{2}-\d{2} (\d{2}:\d{2}:\d{2})[^\]]*\] \[(\w+)\] ?/;
const entries = shallowRef([]);
watch(text, (value) => {
  const list = [];
  for (const line of (value ?? '').split('\n')) {
    const start = entryStart.exec(line);
    if (start) {
      list.push({ head: start[0].trimEnd(), time: start[1], level: start[2], message: line.slice(start[0].length) });
    } else if (list.length && line !== '') {
      list[list.length - 1].message += `\n${line}`;
    }
  }
  entries.value = list.reverse().map((entry, i) => ({ ...entry, id: i, search: `${entry.head} ${entry.message}`.toLowerCase() }));
});

const needle = computed(() => query.value.trim().toLowerCase());
const shown = computed(() => (needle.value ? entries.value.filter((e) => e.search.includes(needle.value)) : entries.value));
const countText = computed(() => {
  const total = entries.value.length.toLocaleString();
  const unit = entries.value.length === 1 ? 'entry' : 'entries';
  return needle.value ? `${shown.value.length.toLocaleString()} of ${total} ${unit}` : `${total} ${unit}`;
});

function match(entry) {
  const index = needle.value ? entry.message.toLowerCase().indexOf(needle.value) : -1;
  return index < 0 ? [0, 0] : [index, needle.value.length];
}

const downloadUrl = computed(() => (file.value ? `/api/logs/v1/${encodeURIComponent(file.value.name)}` : null));
</script>

<template>
  <div class="flex flex-col gap-6">
    <LoadingState v-if="loading && !files" kind="lines" />
    <ErrorState v-else-if="error && !text" title="Couldn’t load the log" :error="error" :message="error.message" @retry="refresh" />
    <EmptyState v-else-if="files.length === 0" :icon="IconScrollText" title="No logs yet" message="The server writes one log file a day." />
    <template v-else>
      <!-- Phones: the log picker (its middle filling the row), the search, then Refresh and
           Download sharing a row equally, then the count. Wider: the picker (one fixed
           width, so stepping days doesn't move anything) and the search on one row; the
           count with Refresh and Download at its right below. -->
      <div class="flex flex-col gap-2 md:flex-row md:items-center">
        <div class="flex min-w-0 items-center gap-1">
          <IconButton :icon="IconChevronLeft" label="Older log" variant="secondary" :disabled="!older" @click="pickDay(older.day)" />
          <div class="min-w-0 flex-1 md:w-80 md:flex-none">
            <Select :model-value="file?.day" :options="dayOptions" prefix="Log" label="Log" fill @update:model-value="pickDay" />
          </div>
          <IconButton :icon="IconChevronRight" label="Newer log" variant="secondary" :disabled="!newer" @click="pickDay(newer.day)" />
        </div>
        <div class="md:min-w-0 md:flex-1">
          <TextInput v-model="query" type="search" clearable :icon="IconSearch" placeholder="Search this day" aria-label="Search this day's log" />
        </div>
      </div>
      <div class="flex flex-col gap-4 md:flex-row-reverse md:items-center md:justify-between">
        <div class="grid grid-cols-2 gap-2 md:flex md:items-center">
          <Button :icon="IconRefreshCw" :loading="loadingText" @click="refresh">Refresh</Button>
          <Button v-if="downloadUrl" :icon="IconDownload" :href="downloadUrl" :download="file.name">Download</Button>
        </div>
        <p class="text-secondary" aria-live="polite">{{ countText }}</p>
      </div>

      <EmptyState v-if="needle && shown.length === 0" :icon="IconSearchX" title="Nothing matches" :message="`No entries contain “${query.trim()}”.`" />
      <ol v-else-if="shown.length" class="flex flex-col gap-2 rounded-card bg-control p-4">
        <li v-for="entry in shown" :key="entry.id" class="text-log break-words whitespace-pre-wrap">
          <span
            :title="entry.head"
            :class="entry.level === 'error' || entry.level === 'fatal' ? 'text-danger-text' : entry.level === 'warn' ? 'text-warning-text' : 'text-on-frame-muted'"
            >{{ entry.time }} [{{ entry.level }}]</span
          >
          <Highlight :text="` ${entry.message}`" :start="match(entry)[0] + (match(entry)[1] ? 1 : 0)" :length="match(entry)[1]" />
        </li>
      </ol>
    </template>
  </div>
</template>
