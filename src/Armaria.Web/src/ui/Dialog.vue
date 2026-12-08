<script setup>
import { onBeforeUnmount, provide, ref, watch } from 'vue';
import { DialogContent, DialogDescription, DialogOverlay, DialogPortal, DialogRoot, DialogTitle } from 'reka-ui';
import Button from './Button.vue';
import { lastMenuTrigger } from './menu.js';
import { useBackCloses } from './backCloses.js';

// A dialog with a title, the content (default slot), and the shared footer:
// Cancel on the left, the primary action on the right, both aligned right.
// Nothing inside applies on a tap; the primary action does.
// Full-screen on phones, with the two buttons spanning the bottom.
const open = defineModel('open', { type: Boolean, default: false });
// Back closes it (backCloses.js).
useBackCloses(open);

defineProps({
  title: { type: String, required: true },
  description: { type: String, default: null },
  // The primary action's label; null hides it (a dialog that only shows something).
  action: { type: String, default: 'Save' },
  actionDisabled: { type: Boolean, default: false },
  // The action is running: its button shows a spinner and Cancel is held.
  busy: { type: Boolean, default: false },
  cancel: { type: String, default: 'Cancel' },
  // The action destroys something (Remove library): its button is red.
  danger: { type: Boolean, default: false },
  // What went wrong with the action, shown just above the footer (field errors go
  // under their fields instead).
  error: { type: String, default: null },
  // Wider on wide screens (48rem instead of 36rem): 80 columns of monospace text.
  wide: { type: Boolean, default: false },
});

const emit = defineEmits(['action']);

// Inside a dialog, a load failure offers no way to another page (ErrorState).
provide('inDialog', true);

// Focus the dialog, not its first field: on a phone a focused field pops up the
// keyboard over half the dialog, and a selected title is replaced by the first key.
// Keyboard users Tab into the fields.
const content = ref(null);
function focusDialog(event) {
  event.preventDefault();
  content.value?.$el?.focus();
}

// On close, focus goes back to what opened the dialog. Opened from a menu item (gone once
// the menu closes), that's the menu's button.
let opener = null;
watch(
  open,
  (value) => {
    if (value) {
      const active = document.activeElement;
      opener = !active || active === document.body || active.closest('[role=menu]') ? lastMenuTrigger() : active;
    }
  },
  { immediate: true },
);

// When the content scrolls, hairlines under the title and above the buttons show there's
// more (the footer's line is always there on phones).
const body = ref(null);
const scrolled = ref(false);
const moreBelow = ref(false);
function measure() {
  const el = body.value;
  scrolled.value = Boolean(el) && el.scrollTop > 0;
  moreBelow.value = Boolean(el) && el.scrollTop + el.clientHeight < el.scrollHeight - 1;
}
let resizeObserver = null;
watch(body, (el) => {
  resizeObserver?.disconnect();
  if (el) {
    resizeObserver = new ResizeObserver(measure);
    resizeObserver.observe(el);
    if (el.firstElementChild) {
      resizeObserver.observe(el.firstElementChild);
    }
    measure();
  }
});
onBeforeUnmount(() => resizeObserver?.disconnect());

function returnFocus(event) {
  if (opener?.isConnected) {
    event.preventDefault();
    opener.focus();
  }
  opener = null;
}
</script>

<template>
  <DialogRoot v-model:open="open">
    <DialogPortal>
      <DialogOverlay class="fixed inset-0 z-40 bg-scrim" />
      <DialogContent
        ref="content"
        tabindex="-1"
        class="outline-none fixed inset-0 z-50 flex flex-col bg-surface text-on-surface md:inset-auto md:top-1/2 md:left-1/2 md:max-h-[85dvh] md:-translate-x-1/2 md:-translate-y-1/2 md:rounded-dialog md:shadow-2xl md:ring-1 md:ring-popover-edge"
        :class="wide ? 'md:w-[min(48rem,calc(100vw-4rem))]' : 'md:w-[min(36rem,calc(100vw-4rem))]'"
        @open-auto-focus="focusDialog"
        @close-auto-focus="returnFocus"
        @interact-outside="busy && $event.preventDefault()"
        @escape-key-down="busy && $event.preventDefault()"
      >
        <header class="flex flex-col gap-1 border-b px-4 pt-6 pb-6 md:px-6" :class="scrolled ? 'border-seam' : 'border-transparent'">
          <DialogTitle class="text-heading">{{ title }}</DialogTitle>
          <DialogDescription v-if="description" class="text-secondary">{{ description }}</DialogDescription>
        </header>
        <div ref="body" class="min-h-0 flex-1 overflow-y-auto px-4 pb-6 md:px-6 md:pb-2" @scroll.passive="measure">
          <slot />
        </div>
        <p v-if="error" role="alert" class="px-4 pb-4 text-body text-danger md:px-6">{{ error }}</p>
        <footer
          class="grid gap-3 border-t border-seam px-4 py-3 pb-[max(0.75rem,env(safe-area-inset-bottom))] md:flex md:justify-end md:px-6 md:pt-4 md:pb-6"
          :class="[action ? 'grid-cols-2' : 'grid-cols-1', moreBelow ? '' : 'md:border-transparent']"
        >
          <Button :disabled="busy" @click="open = false">{{ action ? cancel : 'Close' }}</Button>
          <Button v-if="action" :variant="danger ? 'danger' : 'primary'" :disabled="actionDisabled" :loading="busy" @click="emit('action')">
            {{ action }}
          </Button>
        </footer>
      </DialogContent>
    </DialogPortal>
  </DialogRoot>
</template>
