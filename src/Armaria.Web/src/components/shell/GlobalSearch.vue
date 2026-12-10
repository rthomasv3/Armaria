<script setup>
import { computed, onBeforeUnmount, onMounted, ref, shallowReactive, shallowRef, watch } from 'vue';
import { useRouter } from 'vue-router';
import IconLibraryBig from '~icons/lucide/library-big';
import IconUserRound from '~icons/lucide/user-round';
import { search } from '@/api/search.js';
import { useLiveHints } from '@/composables/useLiveHints.js';
import { useSearchStore } from '@/stores/search.js';
import { markJump } from '@/stores/trail.js';
import Button from '@/ui/Button.vue';
import FilterChip from '@/ui/FilterChip.vue';
import SearchDialog from '@/ui/SearchDialog.vue';
import SearchResult from '@/ui/SearchResult.vue';

// Global search: books, authors and series in every library the user can see, as one
// list (the server orders it: exact name, starts with, contains). Opened by the header's
// search box, the phone's Search tab, Ctrl+K / ⌘K, or / (outside a field). It searches a
// moment after typing stops and keeps showing the last results until new ones arrive;
// the list fetches more as it scrolls. The kind chips are remembered on this device.
const store = useSearchStore();
const router = useRouter();

// `thing`: what you'd type for that kind, for the hint ("Type a title or author.").
const kinds = [
  { kind: 'books', label: 'Books', thing: 'a title' },
  { kind: 'authors', label: 'Authors', thing: 'an author' },
  { kind: 'series', label: 'Series', thing: 'a series' },
];
const allKinds = kinds.map((k) => k.kind);
const kindsKey = 'armaria.searchKinds';

function loadKinds() {
  try {
    const stored = JSON.parse(localStorage.getItem(kindsKey));
    if (Array.isArray(stored)) {
      return allKinds.filter((kind) => stored.includes(kind));
    }
  } catch {
    // Unreadable or blocked: all kinds.
  }
  return [...allKinds];
}

const query = ref('');
const chosen = ref(loadKinds());

watch(chosen, (value) => {
  try {
    localStorage.setItem(kindsKey, JSON.stringify(value));
  } catch {
    // Storage blocked: remembered for this visit only.
  }
});

// "a, b or c" / "a and b": the chosen kinds in the chips' order.
function list(words, last) {
  return words.length < 2 ? (words[0] ?? '') : `${words.slice(0, -1).join(', ')} ${last} ${words[words.length - 1]}`;
}

const chosenKinds = computed(() => kinds.filter((k) => chosen.value.includes(k.kind)));
const placeholder = computed(() => `Search ${list(chosenKinds.value.map((k) => k.label.toLowerCase()), 'and')}`);
// "Type a title, author or series.": only the first keeps its article.
const hint = computed(() => {
  const things = chosenKinds.value.map((k, i) => (i === 0 ? k.thing : k.thing.replace(/^an? /, '')));
  return `Type ${list(things, 'or')}.`;
});

function toggle(kind) {
  chosen.value = chosen.value.includes(kind) ? chosen.value.filter((k) => k !== kind) : allKinds.filter((k) => k === kind || chosen.value.includes(k));
}

function toggleAll() {
  chosen.value = chosen.value.length === allKinds.length ? [] : [...allKinds];
}

// The results on screen: their total, the ones fetched so far (by index), and which
// search they belong to.
const pageSize = 50;
const total = ref(0);
const items = shallowRef(shallowReactive([]));
const shownKey = ref('');
const shownText = ref('');
const pending = ref(false);
const busy = ref(false);
const failed = ref(null);

const typingPause = 150;
// A search quicker than this shows no spinner, so fast ones don't flicker.
const spinnerDelay = 300;
let typingTimer = 0;
let spinnerTimer = 0;
let latest = 0;
let requested = new Set();

function current() {
  return { text: query.value.trim().slice(0, 200), kinds: [...chosen.value] };
}

function clear() {
  latest++;
  clearTimeout(typingTimer);
  clearTimeout(spinnerTimer);
  pending.value = false;
  busy.value = false;
  failed.value = null;
  total.value = 0;
  items.value = shallowReactive([]);
  shownKey.value = '';
  shownText.value = '';
}

async function run() {
  const { text, kinds: searched } = current();
  const key = JSON.stringify([text, searched]);
  const request = ++latest;
  pending.value = true;
  failed.value = null;
  clearTimeout(spinnerTimer);
  spinnerTimer = setTimeout(() => (busy.value = pending.value), spinnerDelay);
  try {
    const page = await search(text, searched, 0, pageSize);
    if (request === latest) {
      const fetched = shallowReactive(new Array(page.total));
      page.results.forEach((result, i) => (fetched[i] = result));
      items.value = fetched;
      total.value = page.total;
      requested = new Set([0]);
      shownKey.value = key;
      shownText.value = text;
    }
  } catch (e) {
    if (request === latest) {
      failed.value = e;
    }
  } finally {
    if (request === latest) {
      pending.value = false;
      busy.value = false;
      clearTimeout(spinnerTimer);
    }
  }
}

function schedule(delay) {
  clearTimeout(typingTimer);
  const { text, kinds: searched } = current();
  if (!text || searched.length === 0) {
    clear();
    return;
  }
  typingTimer = setTimeout(run, delay);
}

watch(query, () => schedule(typingPause));
watch(chosen, () => schedule(0));

// The list scrolled to rows that haven't been fetched: fetch their slices of this search.
async function need({ start, end }) {
  const key = shownKey.value;
  const [text, searched] = key ? JSON.parse(key) : [];
  for (let slice = Math.floor(start / pageSize); slice * pageSize < end; slice++) {
    if (!key || requested.has(slice)) {
      continue;
    }
    requested.add(slice);
    try {
      const page = await search(text, searched, slice * pageSize, pageSize);
      if (shownKey.value === key) {
        page.results.forEach((result, i) => (items.value[slice * pageSize + i] = result));
      }
    } catch {
      // Left as placeholders; scrolling past them again tries again.
      requested.delete(slice);
    }
  }
}

// Each open searches again (the library may have changed); the last query stays, selected.
watch(
  () => store.open,
  (open) => {
    if (open) {
      schedule(0);
    }
  },
);

// What this user can see changed (their libraries, or a library itself): results on
// screen are searched again, and ones kept from the last search aren't shown again.
useLiveHints((hint) => {
  if (hint.type === 'libraries' || hint.type === 'reconnected') {
    if (store.open) {
      schedule(0);
    } else {
      clear();
    }
  }
});

function count(n) {
  return `${n.toLocaleString()} ${n === 1 ? 'book' : 'books'}`;
}

function match(result, field) {
  return result.matchField === field && result.matchLength ? [result.matchStart, result.matchLength] : null;
}

function byline(names) {
  return names?.length ? `by ${names.join(', ')}` : null;
}

function seriesDetail(result) {
  const [first, ...rest] = result.authors ?? [];
  return first ? `${count(result.bookCount)} by ${first}${rest.length ? ' and others' : ''}` : count(result.bookCount);
}

function cover(result) {
  return result.coverUrl ? { src: result.coverUrl, width: result.coverWidth, height: result.coverHeight } : {};
}

const paths = { book: 'books', author: 'authors', series: 'series' };

function choose(index) {
  const result = items.value[index];
  store.open = false;
  // A jump, not going deeper: the result gets its own natural trail.
  markJump();
  router.push(`/${paths[result.kind]}/${result.id}`);
}

// Ctrl+K / ⌘K toggles it anywhere; / opens it unless the user is typing in a field.
function onKeydown(event) {
  if ((event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey && event.key.toLowerCase() === 'k') {
    event.preventDefault();
    store.open = !store.open;
  } else if (event.key === '/' && !event.ctrlKey && !event.metaKey && !event.altKey && !store.open && !typing(event.target)) {
    event.preventDefault();
    store.open = true;
  }
}

function typing(target) {
  return target instanceof HTMLElement && (target.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName));
}

onMounted(() => window.addEventListener('keydown', onKeydown));
onBeforeUnmount(() => {
  window.removeEventListener('keydown', onKeydown);
  clear();
});
</script>

<template>
  <SearchDialog
    v-model:open="store.open"
    v-model:query="query"
    :placeholder="chosen.length ? placeholder : 'Search'"
    :busy="busy"
    :total="total"
    :items="items"
    :results-key="shownKey"
    @need="need"
    @choose="choose"
  >
    <template #filters>
      <FilterChip :pressed="chosen.length === allKinds.length" @toggle="toggleAll">All</FilterChip>
      <FilterChip v-for="option in kinds" :key="option.kind" :pressed="chosen.includes(option.kind)" @toggle="toggle(option.kind)">
        {{ option.label }}
      </FilterChip>
    </template>

    <template #item="{ item }">
      <SearchResult
        v-if="item.kind === 'book'"
        :title="item.name"
        :title-match="match(item, 'name')"
        :detail="item.matchField === 'subtitle' ? item.subtitle : byline(item.authors)"
        :detail-match="match(item, 'subtitle')"
        :cover="cover(item)"
      />
      <SearchResult
        v-else-if="item.kind === 'author'"
        :title="item.name"
        :title-match="match(item, 'name')"
        :detail="item.matchField === 'sortName' ? `${item.sortName} (${count(item.bookCount)})` : count(item.bookCount)"
        :detail-match="match(item, 'sortName')"
        :icon="IconUserRound"
      />
      <SearchResult v-else :title="item.name" :title-match="match(item, 'name')" :detail="seriesDetail(item)" :icon="IconLibraryBig" />
    </template>

    <template #empty>
      <template v-if="chosen.length === 0">Turn on at least one filter to search.</template>
      <template v-else-if="!query.trim()">{{ hint }}</template>
      <span v-else-if="failed" class="flex flex-wrap items-center justify-center gap-3">
        Couldn’t search: {{ failed.message }}
        <Button size="sm" @click="run">Try again</Button>
      </span>
      <template v-else-if="busy">Searching…</template>
      <template v-else-if="!pending && shownText">Nothing matches “{{ shownText }}”.</template>
    </template>
  </SearchDialog>
</template>
