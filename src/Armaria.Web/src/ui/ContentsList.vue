<script setup>
import { nextTick, onMounted, ref } from 'vue';

// A book's contents (the reader's Contents panel; the PDF reader's outline later; UI
// Design -> Reader Screen -> Contents panel): every entry shown, sub-entries indented under their parent (the indent stops growing
// after three levels), the current one in the accent color and weight, its print page at
// the right when the book has a page list. It opens scrolled to the current entry, which
// takes focus; ↑ ↓ move through the entries and Enter (a click) chooses one.
const props = defineProps({
  // { id, label, href, depth, index } in reading order (reader/foliateBook.js).
  entries: { type: Array, required: true },
  currentId: { type: [Number, String], default: null },
  // The print page an entry starts on, or null.
  pageOf: { type: Function, default: () => null },
});
const emit = defineEmits(['choose']);

const list = ref(null);

onMounted(async () => {
  await nextTick();
  list.value?.querySelector('[aria-current]')?.scrollIntoView({ block: 'center' });
});

function onKey(event) {
  if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') {
    return;
  }
  event.preventDefault();
  const buttons = [...list.value.querySelectorAll('button')];
  const at = buttons.indexOf(document.activeElement);
  const next = buttons[Math.min(buttons.length - 1, Math.max(0, at + (event.key === 'ArrowDown' ? 1 : -1)))];
  next?.focus();
  next?.scrollIntoView({ block: 'nearest' });
}

const indent = (depth) => `${1 + Math.min(depth, 3) * 1.25}rem`;
</script>

<template>
  <nav aria-label="Contents">
    <ol ref="list" class="flex flex-col pb-4" @keydown="onKey">
      <li v-for="(entry, i) in entries" :key="entry.id">
        <button
          type="button"
          class="flex min-h-11 w-full items-baseline gap-4 py-2.5 pr-4 text-left transition-colors duration-fast ease-standard hover:bg-control focus-visible:bg-control focus-visible:outline-none"
          :class="entry.id === currentId ? 'text-label text-accent' : 'text-body'"
          :style="{ paddingLeft: indent(entry.depth) }"
          :aria-current="entry.id === currentId ? 'location' : undefined"
          :data-autofocus="entry.id === currentId || (currentId === null && i === 0) ? '' : undefined"
          @click="emit('choose', entry)"
        >
          <span class="min-w-0 flex-1">{{ entry.label }}</span>
          <span v-if="pageOf(entry)" class="text-secondary">{{ pageOf(entry) }}</span>
        </button>
      </li>
    </ol>
  </nav>
</template>
