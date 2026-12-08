<script setup>
import { computed } from 'vue';
import IconCopy from '~icons/lucide/copy';
import IconLookUp from '~icons/lucide/book-a';
import IconSearch from '~icons/lucide/search';
import Icon from './Icon.vue';

// What to do with text selected by touch in the reader: Look up (`lookUp`; only when
// `canLookUp`, a word or a
// phrase of up to 3 words), Search (`search`; only when `canSearch`) and Copy (`copy`): a
// small menu in a row, on the context menu's surface, that the reader places at the bottom
// of the screen, where the system's own menu over a selection never goes. Its buttons look
// 2.25rem tall, so the whole menu fits a phone's bottom page margin (2.75rem) with a little
// room under it, but each still takes a 44 px touch. Pressing a button
// never takes the focus or the selection away (the reader decides what happens to the
// selection).
const props = defineProps({
  canLookUp: { type: Boolean, default: true },
  canSearch: { type: Boolean, default: true },
});
const emit = defineEmits(['lookUp', 'search', 'copy']);

const actions = computed(() =>
  [
    props.canLookUp && { key: 'lookUp', label: 'Look up', icon: IconLookUp },
    props.canSearch && { key: 'search', label: 'Search', icon: IconSearch },
    { key: 'copy', label: 'Copy', icon: IconCopy },
  ].filter(Boolean),
);
</script>

<template>
  <div class="flex w-max rounded-card bg-popover p-1 text-on-surface shadow-lg ring-1 ring-popover-edge" role="toolbar" aria-label="Selected text" @pointerdown.prevent>
    <button
      v-for="action in actions"
      :key="action.key"
      type="button"
      class="relative flex h-9 items-center gap-2 rounded-control px-3 text-body whitespace-nowrap transition-colors duration-fast ease-standard before:absolute before:inset-x-0 before:top-1/2 before:h-11 before:-translate-y-1/2 before:content-[''] active:bg-control-hover"
      @click="emit(action.key)"
    >
      <Icon :icon="action.icon" class="text-on-frame-muted" />
      {{ action.label }}
    </button>
  </div>
</template>
