<script setup>
import { useMenuParts } from './menu.js';

// A non-interactive line at the top of a menu (who's signed in, a book's title).
const { Label } = useMenuParts();
</script>

<template>
  <component :is="Label" class="ellipsis px-3 py-2 text-sm text-on-surface-muted">
    <slot />
  </component>
</template>
