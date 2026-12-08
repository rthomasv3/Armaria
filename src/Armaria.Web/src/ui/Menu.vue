<script setup>
import { DropdownMenuContent, DropdownMenuPortal, DropdownMenuRoot, DropdownMenuTrigger } from 'reka-ui';
import { menuContentClasses, provideMenuKind, rememberMenuTrigger } from './menu.js';

// A menu opened from a button (a ⋮). The #trigger slot is the button (one element,
// e.g. an IconButton); the default slot is the MenuItems.
defineProps({
  align: { type: String, default: 'end' },
});

const open = defineModel('open', { type: Boolean, default: false });

provideMenuKind('dropdown');

function remember(event) {
  rememberMenuTrigger(event.currentTarget);
}
</script>

<template>
  <DropdownMenuRoot v-model:open="open">
    <DropdownMenuTrigger as-child @pointerdown="remember" @keydown="remember">
      <slot name="trigger" />
    </DropdownMenuTrigger>
    <DropdownMenuPortal>
      <DropdownMenuContent :align="align" :side-offset="4" :class="menuContentClasses">
        <slot />
      </DropdownMenuContent>
    </DropdownMenuPortal>
  </DropdownMenuRoot>
</template>
