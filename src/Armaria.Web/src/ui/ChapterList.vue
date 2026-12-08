<script setup>
import { RouterLink } from 'vue-router';
import IconCheck from '~icons/lucide/check';
import BookCover from './BookCover.vue';
import Icon from './Icon.vue';
import ProgressBar from './ProgressBar.vue';

// A comic series' chapters: under volume headers when
// `headers` (a small cover, "Volume 1", "Chapters 1–9 · All read"), else one list. Each
// row: the number, the title, and at the right "✓ Read", a small bar with the percentage,
// or `detail` (the page count). Hairlines between rows; the title underlines on hover.
//   groups: [{ key, title, detail, cover: { src, width, height } | null, rows: [{ key, to,
//             number ("Ch. 12"), title, status ('unread' | 'in_progress' | 'finished'),
//             progress (0..1), detail }] }]
defineProps({
  groups: { type: Array, required: true },
  headers: { type: Boolean, default: false },
});
</script>

<template>
  <div class="flex flex-col gap-8">
    <section v-for="group in groups" :key="group.key" class="flex flex-col gap-2">
      <div v-if="headers" class="flex items-center gap-4">
        <div class="w-10 shrink-0">
          <BookCover :src="group.cover?.src" :width="group.cover?.width" :height="group.cover?.height" :title="group.title" />
        </div>
        <div class="flex min-w-0 flex-col">
          <h3 class="text-subheading">{{ group.title }}</h3>
          <p v-if="group.detail" class="text-secondary">{{ group.detail }}</p>
        </div>
      </div>
      <ul class="flex flex-col">
        <li v-for="row in group.rows" :key="row.key" class="border-b border-seam first:border-t">
          <RouterLink :to="row.to" class="chapter flex min-h-12 items-center gap-4 py-2">
            <span class="w-16 shrink-0 text-label" :class="{ 'text-accent': row.status === 'in_progress' }">{{ row.number }}</span>
            <span class="title min-w-0 flex-1 ellipsis text-body">{{ row.title }}</span>
            <span v-if="row.status === 'in_progress'" class="flex w-24 shrink-0 items-center gap-2">
              <ProgressBar class="flex-1" :value="row.progress ?? 0" />
              <span class="text-secondary">{{ Math.floor((row.progress ?? 0) * 100) }}%</span>
            </span>
            <span v-else-if="row.status === 'finished'" class="flex w-24 shrink-0 items-center justify-end gap-1 text-secondary">
              <Icon :icon="IconCheck" />Read
            </span>
            <span v-else class="w-24 shrink-0 text-right text-secondary">{{ row.detail }}</span>
          </RouterLink>
        </li>
      </ul>
    </section>
  </div>
</template>

<style scoped>
.chapter:hover .title {
  text-decoration: underline;
  text-underline-offset: 0.18em;
}
</style>
