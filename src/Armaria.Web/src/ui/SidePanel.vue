<script setup>
import { ref } from 'vue';
import { DialogContent, DialogOverlay, DialogPortal, DialogRoot, DialogTitle } from 'reka-ui';
import IconX from '~icons/lucide/x';
import IconButton from './IconButton.vue';
import { useBackCloses } from './backCloses.js';

// A panel from the left of the screen (the reader's Contents): full screen on phones, a
// column of 22rem from 48rem, with the page dimmed beside it. A title and a close button
// at the top, the content (default slot) scrolling under them; #top stays above the
// scrolling part (a search field); #title replaces the visible title (tabs), `title` staying
// its accessible name. A tap beside it or Escape closes it. On opening, focus
// goes to the element marked `data-autofocus` (the current entry; a field, its text
// selected), else the panel itself, never the close button.
const open = defineModel('open', { type: Boolean, default: false });
// Back closes it (backCloses.js).
useBackCloses(open);

defineProps({
  title: { type: String, required: true },
});

const content = ref(null);
function focusInside(event) {
  event.preventDefault();
  const el = content.value?.$el;
  const target = el?.querySelector('[data-autofocus]') ?? el;
  target?.focus();
  if (target?.matches('input')) {
    target.select();
  }
}
</script>

<template>
  <DialogRoot v-model:open="open">
    <DialogPortal>
      <DialogOverlay class="overlay fixed inset-0 z-40 bg-scrim" />
      <DialogContent
        ref="content"
        tabindex="-1"
        class="panel fixed inset-0 z-50 flex flex-col bg-surface text-on-surface outline-none md:right-auto md:w-88 md:max-w-[85vw] md:shadow-2xl md:ring-1 md:ring-popover-edge"
        :aria-describedby="undefined"
        @open-auto-focus="focusInside"
      >
        <header class="flex shrink-0 items-center gap-2 py-2 pr-2 pl-4">
          <DialogTitle class="min-w-0 flex-1 text-heading ellipsis" :class="$slots.title ? 'sr-only' : ''">{{ title }}</DialogTitle>
          <slot name="title" />
          <IconButton :icon="IconX" label="Close" :tooltip="false" @click="open = false" />
        </header>
        <div v-if="$slots.top" class="shrink-0">
          <slot name="top" />
        </div>
        <div class="min-h-0 flex-1 overflow-y-auto overscroll-contain">
          <slot />
        </div>
      </DialogContent>
    </DialogPortal>
  </DialogRoot>
</template>

<style scoped>
.panel {
  padding-top: env(safe-area-inset-top);
  padding-bottom: env(safe-area-inset-bottom);
  padding-left: env(safe-area-inset-left);
}

.panel[data-state="open"] {
  animation: panel-in var(--duration-base) var(--ease-standard);
}

.panel[data-state="closed"] {
  animation: panel-out var(--duration-fast) var(--ease-standard);
}

.overlay[data-state="open"] {
  animation: fade-in var(--duration-base) var(--ease-standard);
}

.overlay[data-state="closed"] {
  animation: fade-out var(--duration-fast) var(--ease-standard);
}

@keyframes panel-in {
  from {
    transform: translateX(-100%);
  }
}

@keyframes panel-out {
  to {
    transform: translateX(-100%);
  }
}

@keyframes fade-in {
  from {
    opacity: 0;
  }
}

@keyframes fade-out {
  to {
    opacity: 0;
  }
}
</style>
