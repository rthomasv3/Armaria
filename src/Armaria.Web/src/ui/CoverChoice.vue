<script setup>
import { RadioGroupItem } from 'reka-ui';
import BookCover from './BookCover.vue';

// One cover to pick in a ChoiceGroup (Change cover): the art in its 2:3 slot and a short
// `label` under it ("Current", "From the file"). With no `cover` it's the title-card
// placeholder (the "No cover" choice). Picked, it's accent-tinted and ringed, like a
// pressed FilterChip.
defineProps({
  value: { type: [String, Number], required: true },
  label: { type: String, required: true },
  cover: { type: Object, default: null }, // { src, width, height }
  title: { type: String, required: true },
  author: { type: String, default: null },
});
</script>

<template>
  <!-- Named by its label: the art (or the title card) says nothing new to a screen reader. -->
  <RadioGroupItem
    :value="value"
    :aria-label="label"
    class="group flex min-w-0 flex-col gap-2 rounded-card p-2 text-center ring-accent transition-colors duration-fast ease-standard ring-inset select-none hover:bg-control data-[state=checked]:bg-accent/12 data-[state=checked]:ring-2"
  >
    <BookCover :src="cover?.src" :width="cover?.width" :height="cover?.height" :title="title" :author="author" />
    <span class="text-secondary group-data-[state=checked]:text-accent">{{ label }}</span>
  </RadioGroupItem>
</template>
