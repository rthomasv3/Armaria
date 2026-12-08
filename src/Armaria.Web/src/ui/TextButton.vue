<script setup>
import Icon from './Icon.vue';

// A button that reads as text in a line (the reader's "Back to p. 43"): the size of the text
// around it, accent color, underlined on hover, with an optional icon before it. Its touch
// area reaches 44 px without making the line taller.
defineProps({
  icon: { type: [Object, Function], default: null },
  type: { type: String, default: 'button' },
});
</script>

<template>
  <button
    :type="type"
    class="relative inline-flex min-w-0 items-center gap-1.5 text-accent decoration-[0.06em] underline-offset-[0.18em] hover:underline before:absolute before:-inset-x-2 before:top-1/2 before:h-11 before:-translate-y-1/2 before:content-['']"
  >
    <Icon v-if="icon" :icon="icon" class="shrink-0" />
    <span class="ellipsis"><slot /></span>
  </button>
</template>
