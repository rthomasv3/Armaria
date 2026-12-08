<script setup>
import { TooltipProvider } from 'reka-ui';
import Toaster from './Toaster.vue';

// Wraps the whole app (App.vue) with what the shared components need from above: the
// tooltip settings and the Toaster.
// Tooltips: each waits its own 700 ms (no skipping the delay after another has shown), and
// focus opens one only from the keyboard, so a button that gets focus back when its menu
// closes doesn't leave its tooltip stuck open.
</script>

<template>
  <TooltipProvider :delay-duration="700" :skip-delay-duration="0" ignore-non-keyboard-focus>
    <slot />
    <Toaster />
  </TooltipProvider>
</template>
