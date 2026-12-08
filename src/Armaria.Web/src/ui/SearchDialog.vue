<script setup>
import { computed, onBeforeUnmount, ref, useId, watch } from 'vue';
import { DialogContent, DialogDescription, DialogOverlay, DialogPortal, DialogRoot, DialogTitle } from 'reka-ui';
import IconLoader from '~icons/lucide/loader-circle';
import IconSearch from '~icons/lucide/search';
import IconX from '~icons/lucide/x';
import Button from './Button.vue';
import Icon from './Icon.vue';
import Skeleton from './Skeleton.vue';
import { useBackCloses } from './backCloses.js';

// The search dialog: the field, a row of filters (#filters),
// and every result in one windowed list, so a search with thousands of results scrolls
// as easily as one with three. Rows have one fixed height and only those near the view
// exist; `need` asks for the results they show (items is sparse, by index: a missing one
// shows a placeholder row). #item renders one: { item, index }.
// Arrow keys, Page Up/Down and Enter work from the field; the pointer moves the
// selection too. Near the top of the window on wide screens, full-screen on phones (with
// Cancel). The field opens with the last query selected, so typing replaces it; its × clears
// it, and Escape only closes the dialog (a plain text field: a search one empties on Escape).
const open = defineModel('open', { type: Boolean, default: false });
// Back closes it (backCloses.js).
useBackCloses(open);
const query = defineModel('query', { type: String, default: '' });

const props = defineProps({
  placeholder: { type: String, default: 'Search' },
  // A search is running: a spinner at the end of the field. The caller decides when
  // (only once a search is slow enough to notice).
  busy: { type: Boolean, default: false },
  // How many results there are in all; items holds the ones fetched so far.
  total: { type: Number, default: 0 },
  items: { type: Array, default: () => [] },
  // Changes whenever a different set of results arrives: the selection goes back to the top.
  resultsKey: { type: String, default: '' },
});

// need: { start, end } (end exclusive), the rows on or near the screen.
// choose: the index of the picked result.
const emit = defineEmits(['need', 'choose']);

const rowRem = 3.5;
const overscan = 4;
const listId = `${useId()}-results`;
const input = ref(null);
const list = ref(null);
const selected = ref(0);
const scrollTop = ref(0);
const viewHeight = ref(0);
const rem = ref(16);

const rowPx = computed(() => rowRem * rem.value);
const rows = computed(() => {
  const view = viewHeight.value || rowPx.value * 8;
  const first = Math.max(0, Math.floor(scrollTop.value / rowPx.value) - overscan);
  const last = Math.min(props.total, Math.ceil((scrollTop.value + view) / rowPx.value) + overscan);
  const indexes = [];
  for (let i = first; i < last; i++) {
    indexes.push(i);
  }
  return indexes;
});

watch(rows, (indexes) => {
  if (indexes.length) {
    emit('need', { start: indexes[0], end: indexes[indexes.length - 1] + 1 });
  }
});

watch(
  () => props.resultsKey,
  () => {
    selected.value = 0;
    scrollTop.value = 0;
    if (list.value) {
      list.value.scrollTop = 0;
    }
  },
);

let resizeObserver = null;
function measure() {
  rem.value = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
  viewHeight.value = list.value?.clientHeight ?? 0;
}
watch(list, (element) => {
  resizeObserver?.disconnect();
  if (element) {
    measure();
    scrollTop.value = element.scrollTop;
    resizeObserver = new ResizeObserver(measure);
    resizeObserver.observe(element);
  }
});
onBeforeUnmount(() => resizeObserver?.disconnect());

const pageRows = computed(() => Math.max(1, Math.floor((viewHeight.value || rowPx.value * 8) / rowPx.value) - 1));

// The selected row may not exist yet, so it's kept in view from its index.
function select(index) {
  if (!props.total) {
    return;
  }
  selected.value = Math.max(0, Math.min(props.total - 1, index));
  const element = list.value;
  if (element) {
    const top = selected.value * rowPx.value;
    if (top < element.scrollTop) {
      element.scrollTop = top;
    } else if (top + rowPx.value > element.scrollTop + element.clientHeight) {
      element.scrollTop = top + rowPx.value - element.clientHeight;
    }
  }
}

function choose(index) {
  if (index < props.total && props.items[index]) {
    emit('choose', index);
  }
}

function onKeydown(event) {
  if (event.isComposing) {
    return;
  }
  const moves = { ArrowDown: 1, ArrowUp: -1, PageDown: pageRows.value, PageUp: -pageRows.value };
  if (event.key in moves) {
    select(selected.value + moves[event.key]);
  } else if (event.key === 'Enter') {
    choose(selected.value);
  } else {
    return;
  }
  event.preventDefault();
}

function focusField(event) {
  event.preventDefault();
  input.value?.focus();
  input.value?.select();
}

// The clear button (as TextInput's): empties the field, the focus stays in it.
function clearQuery() {
  query.value = '';
  input.value?.focus();
}

const optionId = (index) => `${listId}-${index}`;
const activeId = computed(() => (props.total && rows.value.includes(selected.value) ? optionId(selected.value) : undefined));
const countText = computed(() => `${props.total.toLocaleString()} ${props.total === 1 ? 'result' : 'results'}`);
</script>

<template>
  <DialogRoot v-model:open="open">
    <DialogPortal>
      <DialogOverlay class="fixed inset-0 z-40 bg-scrim" />
      <DialogContent
        class="fixed inset-0 z-50 flex flex-col bg-surface text-on-surface outline-none md:inset-auto md:top-[12dvh] md:left-1/2 md:max-h-[76dvh] md:w-[min(42rem,calc(100vw-4rem))] md:-translate-x-1/2 md:overflow-hidden md:rounded-dialog md:shadow-2xl md:ring-1 md:ring-popover-edge"
        @open-auto-focus="focusField"
      >
        <DialogTitle class="sr-only">Search</DialogTitle>
        <DialogDescription class="sr-only">Books, authors and series in every library you can see.</DialogDescription>

        <div class="flex shrink-0 flex-col gap-2 border-b border-seam px-4 pt-2 pb-3 md:px-5">
          <div class="flex items-center gap-2.5">
            <Icon :icon="IconSearch" class="text-on-frame-muted" />
            <input
              ref="input"
              v-model="query"
              type="text"
              role="combobox"
              aria-label="Search"
              aria-autocomplete="list"
              :aria-expanded="total > 0"
              :aria-controls="listId"
              :aria-activedescendant="activeId"
              :placeholder="placeholder"
              enterkeyhint="search"
              autocomplete="off"
              spellcheck="false"
              class="h-control-md min-w-0 flex-1 bg-transparent text-body outline-none placeholder:text-on-frame-muted"
              @keydown="onKeydown"
            />
            <button
              v-if="query"
              type="button"
              aria-label="Clear"
              class="inline-flex size-control-md shrink-0 items-center justify-center rounded-control text-on-frame-muted transition-colors duration-fast ease-standard hover:text-on-surface focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-accent"
              @click="clearQuery"
            >
              <Icon :icon="IconX" />
            </button>
            <Icon v-if="busy" :icon="IconLoader" label="Searching" class="animate-spin text-on-frame-muted" />
            <Button variant="ghost" class="md:hidden" @click="open = false">Cancel</Button>
          </div>
          <div v-if="$slots.filters" class="-mx-4 flex gap-2 overflow-x-auto px-4 scrollbar-none md:mx-0 md:flex-wrap md:px-0">
            <slot name="filters" />
          </div>
        </div>

        <div
          v-if="total > 0"
          :id="listId"
          ref="list"
          role="listbox"
          aria-label="Results"
          class="min-h-0 flex-1 overflow-y-auto md:max-h-[28rem] md:flex-none"
          @scroll.passive="scrollTop = $event.target.scrollTop"
        >
          <div class="relative" :style="{ height: `${total * rowRem}rem` }">
            <div
              v-for="index in rows"
              :id="optionId(index)"
              :key="index"
              role="option"
              :aria-selected="index === selected"
              class="absolute inset-x-2 flex cursor-pointer items-center rounded-control px-3 select-none"
              :class="index === selected ? 'bg-control-hover' : ''"
              :style="{ top: `${index * rowRem}rem`, height: `${rowRem}rem` }"
              @pointermove="selected = index"
              @click="choose(index)"
            >
              <slot v-if="items[index]" name="item" :item="items[index]" :index="index" />
              <div v-else class="flex flex-1 items-center gap-3" aria-hidden="true">
                <Skeleton class="h-10.5 w-7 rounded-cover" />
                <div class="flex flex-1 flex-col gap-1.5">
                  <Skeleton class="h-4 w-2/3" />
                  <Skeleton class="h-3 w-1/3" />
                </div>
              </div>
            </div>
          </div>
        </div>
        <div v-else class="flex-1 px-5 py-8 text-center text-body text-on-surface-muted md:flex-none">
          <slot name="empty" />
        </div>

        <!-- On touch screens there are no keys to hint at, so an empty footer is hidden. -->
        <div
          class="shrink-0 items-center gap-4 border-t border-seam px-5 py-2 pb-[max(0.5rem,env(safe-area-inset-bottom))] text-secondary"
          :class="total > 0 ? 'flex' : 'hidden pointer-fine:flex'"
        >
          <span v-if="total > 0">{{ countText }}</span>
          <span class="ml-auto hidden gap-4 pointer-fine:flex">
            <span>↑ ↓ to move</span>
            <span>Enter to open</span>
            <span>Esc to close</span>
          </span>
        </div>
      </DialogContent>
    </DialogPortal>
  </DialogRoot>
</template>
