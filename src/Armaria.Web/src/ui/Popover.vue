<script setup>
import { ref } from 'vue';
import { PopoverAnchor, PopoverContent, PopoverPortal, PopoverRoot, PopoverTrigger } from 'reka-ui';

// A panel of controls under a button (the reader's settings on wide screens). The #trigger
// slot is the button (one element, e.g. an IconButton); the default slot is the panel's
// content, which scrolls when it doesn't fit under the button. `label` names the panel for
// screen readers.
// With `anchor` instead of a trigger (a box on the screen: { getBoundingClientRect() }) it
// opens by that box, under it or above it when there's no room (the reader's dictionary,
// by the selected word), at most 24rem tall; the panel itself takes the focus, and nothing
// is focused again when it closes.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  label: { type: String, required: true },
  align: { type: String, default: 'end' },
  anchor: { type: Object, default: null },
});

const content = ref(null);

function onOpenFocus(event) {
  if (props.anchor) {
    event.preventDefault();
    content.value?.$el?.focus();
  }
}

function onCloseFocus(event) {
  if (props.anchor) {
    event.preventDefault();
  }
}
</script>

<template>
  <PopoverRoot v-model:open="open">
    <PopoverAnchor v-if="anchor" :reference="anchor" />
    <PopoverTrigger v-else as-child>
      <slot name="trigger" />
    </PopoverTrigger>
    <PopoverPortal>
      <PopoverContent
        ref="content"
        :align="align"
        :side-offset="6"
        :collision-padding="12"
        role="dialog"
        :aria-label="label"
        tabindex="-1"
        class="z-50 w-100 pt-2 max-w-[calc(100vw-1.5rem)] overflow-y-auto overscroll-contain rounded-dialog bg-surface text-on-surface shadow-2xl ring-1 ring-popover-edge outline-none"
        :class="anchor ? 'max-h-[min(24rem,var(--reka-popover-content-available-height))]' : 'max-h-(--reka-popover-content-available-height)'"
        @open-auto-focus="onOpenFocus"
        @close-auto-focus="onCloseFocus"
      >
        <slot />
      </PopoverContent>
    </PopoverPortal>
  </PopoverRoot>
</template>
