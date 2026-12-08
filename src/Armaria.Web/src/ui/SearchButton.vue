<script setup>
import IconSearch from '~icons/lucide/search';
import { controlHeight, controlPadding, isSize } from './controls.js';
import Icon from './Icon.vue';

// The header's search box. It looks like a field but opens the search dialog
// (emits `select`); the shortcut hint shows the platform's modifier key. It fills the
// width it's given.
defineProps({
  placeholder: { type: String, default: 'Search' },
  size: { type: String, default: 'md', validator: isSize },
});

const emit = defineEmits(['select']);

const isMac = /Mac|iPhone|iPad/.test(navigator.platform || navigator.userAgent);
const shortcut = isMac ? '⌘K' : 'Ctrl K';
</script>

<template>
  <button
    type="button"
    class="flex w-full min-w-0 items-center gap-2 rounded-control bg-field text-body text-on-frame-muted ring-1 ring-seam ring-inset transition-colors duration-fast ease-standard hover:text-on-surface"
    :class="[controlHeight[size], controlPadding[size]]"
    aria-keyshortcuts="Control+K Meta+K /"
    @click="emit('select')"
  >
    <Icon :icon="IconSearch" />
    <span class="ellipsis">{{ placeholder }}</span>
    <kbd class="ml-auto shrink-0 font-[inherit] text-sm">{{ shortcut }}</kbd>
  </button>
</template>
