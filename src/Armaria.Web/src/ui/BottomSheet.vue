<script setup>
import { computed, ref } from 'vue';
import { DialogContent, DialogPortal, DialogRoot, DialogTitle } from 'reka-ui';
import { useBackCloses } from './backCloses.js';

// A sheet from the bottom of a phone's screen (the reader's settings). It opens at about
// half height, so what it changes stays in view above it; its handle drags it up to nearly
// full height or down to close, and a tap on the handle switches between the two. The
// content scrolls inside at either height. Nothing dims the page behind it; a tap there,
// Escape or dragging down closes it. `label` names it for screen readers (no visible title).
// Not modal: the page stays live behind it, so a tap there reaches the page as soon as the
// sheet closes. (Modal, the page ignores every tap until the sheet's closing animation has
// finished and it's gone.) A page in an iframe (the reader's book) never tells the sheet
// it was tapped: the page closes it itself.
const open = defineModel('open', { type: Boolean, default: false });
// Back closes it (backCloses.js).
useBackCloses(open);

defineProps({
  label: { type: String, required: true },
});

// Heights, as a share of the screen's.
const half = 55;
const tall = 92;
const height = ref(half);
const settling = ref(false);

let drag = null;

function screenHeight() {
  return window.visualViewport?.height ?? window.innerHeight;
}

function onDown(event) {
  event.currentTarget.setPointerCapture(event.pointerId);
  drag = { y: event.clientY, start: height.value, moved: false };
  settling.value = false;
}

function onMove(event) {
  if (!drag) {
    return;
  }
  const dy = event.clientY - drag.y;
  if (Math.abs(dy) > 4) {
    drag.moved = true;
  }
  height.value = Math.min(tall, Math.max(10, drag.start - (dy / screenHeight()) * 100));
}

function onUp() {
  if (!drag) {
    return;
  }
  const { moved, start } = drag;
  drag = null;
  settling.value = true;
  if (!moved) {
    height.value = start >= tall ? half : tall;
  } else if (height.value < half * 0.6) {
    open.value = false;
    height.value = half;
  } else {
    height.value = height.value > (half + tall) / 2 ? tall : half;
  }
}

function onOpenChange(value) {
  if (value) {
    height.value = half;
  }
}

// Focus the sheet itself, not its first control (a tap on a control would change it).
const content = ref(null);
function focusSheet(event) {
  event.preventDefault();
  content.value?.$el?.focus();
}

const style = computed(() => ({ height: `${height.value}dvh` }));
const handleLabel = computed(() => (height.value >= tall ? 'Make shorter' : 'Make taller'));
</script>

<template>
  <DialogRoot v-model:open="open" :modal="false" @update:open="onOpenChange">
    <DialogPortal>
      <DialogContent
        ref="content"
        tabindex="-1"
        class="sheet fixed inset-x-0 bottom-0 z-50 flex flex-col rounded-t-dialog bg-surface text-on-surface shadow-2xl ring-1 ring-popover-edge outline-none"
        :class="settling ? 'settling' : ''"
        :style="style"
        :aria-describedby="undefined"
        @open-auto-focus="focusSheet"
      >
        <DialogTitle class="sr-only">{{ label }}</DialogTitle>
        <button
          type="button"
          class="handle grid h-7 shrink-0 cursor-grab touch-none place-items-center"
          :aria-label="handleLabel"
          @pointerdown="onDown"
          @pointermove="onMove"
          @pointerup="onUp"
          @pointercancel="onUp"
        >
          <span class="h-1.25 w-10 rounded-full bg-on-surface-muted opacity-50" />
        </button>
        <div class="min-h-0 flex-1 overflow-y-auto overscroll-contain">
          <slot />
        </div>
      </DialogContent>
    </DialogPortal>
  </DialogRoot>
</template>

<style scoped>
.sheet {
  padding-bottom: env(safe-area-inset-bottom);
}

.sheet[data-state="open"] {
  animation: sheet-in var(--duration-base) var(--ease-standard);
}

.sheet[data-state="closed"] {
  animation: sheet-out var(--duration-fast) var(--ease-standard);
}

.settling {
  transition: height var(--duration-base) var(--ease-standard);
}

@keyframes sheet-in {
  from {
    transform: translateY(100%);
  }
}

@keyframes sheet-out {
  to {
    transform: translateY(100%);
  }
}
</style>
