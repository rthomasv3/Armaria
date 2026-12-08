<script setup>
import { computed, ref, watch } from 'vue';
import IconCopy from '~icons/lucide/copy';
import IconLookUp from '~icons/lucide/book-a';
import IconSearch from '~icons/lucide/search';
import { define } from '@/api/dictionary.js';
import { copyText, lookupText } from '@/reader/wordLookup.js';
import BottomSheet from '@/ui/BottomSheet.vue';
import ContextMenu from '@/ui/ContextMenu.vue';
import Definition from '@/ui/Definition.vue';
import MenuItem from '@/ui/MenuItem.vue';
import Popover from '@/ui/Popover.vue';

// The reader's dictionary: a
// word's definitions in a sheet on phones and in a popover by the word from 48rem (`wide`),
// and the mouse's right-click menu inside the book (Look up "gloaming", Copy), which takes
// the browser's place there. The reader works out the word and where it is
// (reader/wordLookup.js) and calls `lookUp(text, rect)` (touch: a selection of up to 3
// words) or `openMenu({ x, y, text, rect })` (a right-click). A lookup that takes a moment
// opens with placeholders; one that fails offers Try again. `v-model:open` is whether the
// definition shows. The menu's Search (`canSearch`) is the reader's: `search` with the text.
const open = defineModel('open', { type: Boolean, default: false });

defineProps({
  wide: { type: Boolean, default: false },
  canSearch: { type: Boolean, default: false },
});
const emit = defineEmits(['search']);

const word = ref('');
const result = ref(null);
const status = ref('ready');
const anchor = ref(null);
const cache = new Map();
let request = 0;
let rect = null;

const label = computed(() => `Definition of “${word.value}”`);

// A lookup that comes back after the definition was closed (or another word was looked up)
// is dropped.
watch(open, (value) => {
  if (!value) {
    request++;
  }
});

async function lookUp(text, box) {
  const looked = lookupText(text);
  if (!looked) {
    open.value = false;
    return;
  }
  rect = box;
  anchor.value = { getBoundingClientRect: () => rect };
  if (open.value && looked === word.value && status.value !== 'failed') {
    return;
  }
  const id = ++request;
  word.value = looked;
  result.value = null;
  status.value = 'loading';
  // Quick answers open with their definition; a slow one opens with placeholders.
  const slow = setTimeout(() => id === request && (open.value = true), 300);
  try {
    const found = cache.get(looked) ?? (await define(looked));
    cache.set(looked, found);
    if (id === request) {
      result.value = found;
      status.value = 'ready';
    }
  } catch {
    if (id === request) {
      status.value = 'failed';
    }
  } finally {
    clearTimeout(slow);
    if (id === request) {
      open.value = true;
    }
  }
}

// The right-click menu: Look up for a word or a phrase of up to 3 words, Search and Copy
// for any text.
const menu = ref(null);
const menuText = ref('');
const menuWord = computed(() => lookupText(menuText.value));
let menuRect = null;

function openMenu({ x, y, text, rect: box }) {
  menuText.value = text;
  menuRect = box;
  menu.value?.openAt(x, y);
}

function copy() {
  copyText(menuText.value);
}

defineExpose({ lookUp, openMenu });
</script>

<template>
  <BottomSheet v-if="!wide" v-model:open="open" :label="label">
    <Definition :word="word" :result="result" :status="status" @retry="lookUp(word, rect)" />
  </BottomSheet>
  <Popover v-else v-model:open="open" :anchor="anchor" align="center" :label="label">
    <Definition :word="word" :result="result" :status="status" @retry="lookUp(word, rect)" />
  </Popover>

  <ContextMenu ref="menu">
    <span class="pointer-events-none fixed top-0 left-0 size-0" aria-hidden="true" />
    <template #menu>
      <MenuItem v-if="menuWord" :icon="IconLookUp" @select="lookUp(menuWord, menuRect)">Look up “{{ menuWord }}”</MenuItem>
      <MenuItem v-if="canSearch" :icon="IconSearch" @select="emit('search', menuText)">Search</MenuItem>
      <MenuItem :icon="IconCopy" @select="copy">Copy</MenuItem>
    </template>
  </ContextMenu>
</template>
