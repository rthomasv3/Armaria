<script setup>
import { RadioGroupItem } from 'reka-ui';
import IconBook from '~icons/lucide/book';
import BookCover from './BookCover.vue';
import Icon from './Icon.vue';

// One result to pick in a ChoiceGroup (Identify): a small cover, the title and subtitle,
// and `details` as lines under them (authors, "1902 · Penguin"). Picked, it's
// accent-tinted and ringed, like a CoverChoice. With no cover it shows a book icon: the
// placeholder's title can't be read this small.
defineProps({
  value: { type: [String, Number], required: true },
  title: { type: String, required: true },
  subtitle: { type: String, default: null },
  details: { type: Array, default: () => [] },
  cover: { type: Object, default: null }, // { src, width, height }
});
</script>

<template>
  <RadioGroupItem
    :value="value"
    class="group flex min-w-0 items-center gap-4 rounded-card p-2 text-left ring-accent transition-colors duration-fast ease-standard ring-inset select-none hover:bg-control data-[state=checked]:bg-accent/12 data-[state=checked]:ring-2"
  >
    <div class="w-14 shrink-0">
      <BookCover v-if="cover?.src" :src="cover.src" :width="cover.width" :height="cover.height" :title="title" />
      <span v-else class="grid aspect-2/3 place-items-center rounded-cover bg-nav-active text-heading text-on-frame-muted">
        <Icon :icon="IconBook" />
      </span>
    </div>
    <div class="flex min-w-0 flex-col gap-0.5">
      <span class="line-clamp-2 text-label group-data-[state=checked]:text-accent">{{ title }}</span>
      <span v-if="subtitle" class="line-clamp-2 text-secondary italic">{{ subtitle }}</span>
      <span v-for="line in details" :key="line" class="ellipsis text-secondary">{{ line }}</span>
    </div>
  </RadioGroupItem>
</template>
