<script setup>
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import IconSearch from '~icons/lucide/search';
import { minQuery } from '@/reader/bookSearch.js';
import MatchList from '@/ui/MatchList.vue';
import SidePanel from '@/ui/SidePanel.vue';
import TextInput from '@/ui/TextInput.vue';

// The reader's search panel: the
// side panel Contents uses (full screen on phones), with the field at the top and the
// results under it, grouped by chapter. It searches as you type, after a short pause, from
// 2 characters; Enter searches at once. The field's × (or emptying it) ends the search.
// While it runs a thin line under the field shows how far it's got and results arrive as
// they're found; then "42 results". Choosing a result is the reader's (`choose`).
// Opening with results shows the list at the current one (no keyboard popping up over it);
// without, or with `fieldFirst` (Ctrl / ⌘ + F), the field takes the focus, its text
// selected. `focusField()`: Ctrl / ⌘ + F with it already open.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  // reader/bookSearch.js
  search: { type: Object, required: true },
  isPdf: { type: Boolean, default: false },
  fieldFirst: { type: Boolean, default: false },
  // Opened for selected text (its search already started): the panel itself takes the focus
  // while the results arrive, never the field, so no keyboard comes up over them.
  listFirst: { type: Boolean, default: false },
});
const emit = defineEmits(['choose']);

const field = ref(null);
const list = ref(null);
const s = props.search;

let timer = 0;
watch(s.query, (text) => {
  clearTimeout(timer);
  if (!text) {
    s.end();
  } else if (text.trim() === s.searched.value) {
    // Only spaces changed: the same search.
  } else if (text.trim().length < minQuery) {
    s.run('');
  } else {
    timer = setTimeout(() => s.run(text), 500);
  }
});
onBeforeUnmount(() => clearTimeout(timer));

function onKeydown(event) {
  if (event.key === 'Enter') {
    clearTimeout(timer);
    if (s.query.value.trim() !== s.searched.value || !s.running.value) {
      s.run(s.query.value);
    }
  } else if (event.key === 'ArrowDown' && s.results.value.length) {
    event.preventDefault();
    list.value?.focus();
  }
}

function focusField() {
  field.value?.focus();
  field.value?.select();
}
defineExpose({ focusField });

const currentId = computed(() => s.results.value[s.current.value]?.id ?? null);

const message = computed(() => {
  if (!s.finished.value || s.results.value.length) {
    return null;
  }
  if (s.textless.value) {
    return props.isPdf ? 'This PDF is scanned pages with no text to search.' : 'This book has no text to search.';
  }
  return null;
});
</script>

<template>
  <SidePanel v-model:open="open" title="Search">
    <template #top>
      <div class="relative px-4 pt-1 pb-3">
        <TextInput
          ref="field"
          v-model="s.query.value"
          type="search"
          clearable
          :icon="IconSearch"
          placeholder="Search in book"
          aria-label="Search in book"
          autocomplete="off"
          spellcheck="false"
          :data-autofocus="!listFirst && (fieldFirst || !s.results.value.length) ? '' : undefined"
          @keydown="onKeydown"
        />
        <div v-if="s.running.value" class="absolute inset-x-4 bottom-1.5 h-0.75 overflow-hidden rounded-full bg-track" aria-hidden="true">
          <div class="h-full rounded-full bg-accent" :style="{ width: `${Math.max(4, s.progress.value * 100)}%` }" />
        </div>
      </div>
      <p v-if="message || s.summary.value" class="px-4 pb-2 text-secondary" role="status">{{ message ?? s.summary.value }}</p>
    </template>
    <MatchList
      v-if="s.results.value.length"
      ref="list"
      :results="s.results.value"
      :current-id="currentId"
      :focus-current="!fieldFirst"
      @choose="emit('choose', $event)"
      @leave="focusField"
    />
    <p v-if="s.limited.value" class="px-4 pb-6 text-secondary">
      Showing the first {{ s.results.value.length.toLocaleString() }}. A longer phrase narrows them down.
    </p>
  </SidePanel>
</template>
