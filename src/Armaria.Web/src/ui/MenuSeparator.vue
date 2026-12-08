<script setup>
import { useMenuParts } from './menu.js';

const { Separator } = useMenuParts();
</script>

<!-- The menu's own edge colour: `seam` is the same shade as a dark-mode menu. -->

<template>
  <component :is="Separator" class="mx-2 my-1 border-t border-popover-edge" />
</template>
