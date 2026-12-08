<script setup>
import { RouterLink } from 'vue-router';

// A link inside text (an author, a series, a genre): accent color, underlined on hover.
// `to` is a route; `href` is an outside link (opens in a new tab).
defineProps({
  to: { type: [String, Object], default: null },
  href: { type: String, default: null },
});

const classes =
  'text-accent decoration-[0.06em] underline-offset-[0.18em] hover:underline';
</script>

<template>
  <RouterLink v-if="to" :to="to" :class="classes"><slot /></RouterLink>
  <a v-else :href="href" target="_blank" rel="noopener noreferrer" :class="classes"><slot /></a>
</template>
