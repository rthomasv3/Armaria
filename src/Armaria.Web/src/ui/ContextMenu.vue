<script setup>
import { ref } from 'vue';
import { ContextMenuContent, ContextMenuPortal, ContextMenuRoot, ContextMenuTrigger } from 'reka-ui';
import { menuContentClasses, provideMenuKind } from './menu.js';

// Right-click (mouse) or long-press (touch) on the default slot (one element) opens
// the #menu slot's MenuItems. Long-pressable content should turn off the image callout
// and text selection (BookCard does).
// `openAt(x, y)` opens it at a point on the screen for a right-click this page never saw
// (the reader's book, whose chapters are iframes); the default slot is then an empty,
// invisible element.
const open = defineModel('open', { type: Boolean, default: false });

defineProps({
  disabled: { type: Boolean, default: false },
});

provideMenuKind('context');

const trigger = ref(null);

function openAt(x, y) {
  trigger.value?.$el?.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true, clientX: x, clientY: y, button: 2 }));
}

defineExpose({ openAt });
</script>

<template>
  <ContextMenuRoot @update:open="open = $event">
    <ContextMenuTrigger ref="trigger" as-child :disabled="disabled">
      <slot />
    </ContextMenuTrigger>
    <ContextMenuPortal>
      <ContextMenuContent :class="menuContentClasses">
        <slot name="menu" />
      </ContextMenuContent>
    </ContextMenuPortal>
  </ContextMenuRoot>
</template>
