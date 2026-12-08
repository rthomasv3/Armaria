<script setup>
import IconChevronLeft from '~icons/lucide/chevron-left';
import IconChevronRight from '~icons/lucide/chevron-right';
import IconX from '~icons/lucide/x';
import IconButton from './IconButton.vue';

// Stepping through search results (the reader's, after a result is chosen): ‹ "3 of 42" ›
// then the query and an ×, one group at the start of the line.
// ‹ › go to the previous / next result (`prev`, `next`), the query shows the results again
// (`show`), × ends the search (`end`). Touch-sized buttons; the query is cut short with an
// ellipsis when the line is narrow.
defineProps({
  // "3 of 42"
  position: { type: String, required: true },
  query: { type: String, required: true },
  canPrev: { type: Boolean, default: true },
  canNext: { type: Boolean, default: true },
});
const emit = defineEmits(['prev', 'next', 'show', 'end']);
</script>

<template>
  <div class="flex min-w-0 items-center gap-0.5 text-sm text-on-frame-muted" role="group" aria-label="Search results">
    <IconButton :icon="IconChevronLeft" label="Previous result" :disabled="!canPrev" @click="emit('prev')" />
    <span class="whitespace-nowrap text-on-surface tabular-nums" aria-live="polite">{{ position }}</span>
    <IconButton :icon="IconChevronRight" label="Next result" :disabled="!canNext" @click="emit('next')" />
    <button
      type="button"
      class="h-control-md min-w-0 rounded-control px-2 text-left transition-colors duration-fast ease-standard hover:text-on-surface focus-visible:outline-2 focus-visible:outline-accent"
      :aria-label="`Show the results for “${query}”`"
      @click="emit('show')"
    >
      <span class="block ellipsis">“{{ query }}”</span>
    </button>
    <IconButton :icon="IconX" label="End the search" @click="emit('end')" />
  </div>
</template>
