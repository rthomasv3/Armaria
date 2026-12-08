<script setup>
import { computed } from 'vue';

// Text with one part marked (a search match): `start` and `length` in the text's own
// characters. No length, no mark.
const props = defineProps({
  text: { type: String, default: '' },
  start: { type: Number, default: 0 },
  length: { type: Number, default: 0 },
});

const parts = computed(() => {
  const { text, start, length } = props;
  if (!length || start < 0 || start + length > text.length) {
    return null;
  }
  return [text.slice(0, start), text.slice(start, start + length), text.slice(start + length)];
});
</script>

<template>
  <span v-if="parts">{{ parts[0] }}<mark class="bg-transparent font-semibold text-accent">{{ parts[1] }}</mark>{{ parts[2] }}</span>
  <span v-else>{{ text }}</span>
</template>
