<script setup>
import { bookGridClasses, bookRowClasses } from './book.js';
import BookCardSkeleton from './BookCardSkeleton.vue';
import Skeleton from './Skeleton.vue';

// Skeletons in the shape of what's loading, so nothing jumps when the data arrives:
//   grid   book cards in the library grid
//   row    book cards in a Home row
//   book   a book page (cover and text)
//   now    Home's opening block (components/books/NowReading.vue: same grid and lines)
//   lines  a few lines of text (lists, details)
defineProps({
  kind: { type: String, default: 'lines', validator: (v) => ['grid', 'row', 'book', 'now', 'lines'].includes(v) },
  count: { type: Number, default: 12 },
});
</script>

<template>
  <div role="status" aria-live="polite">
    <span class="sr-only">Loading</span>

    <div v-if="kind === 'grid' || kind === 'row'" :class="kind === 'grid' ? bookGridClasses : bookRowClasses">
      <BookCardSkeleton v-for="i in count" :key="i" />
    </div>

    <div v-else-if="kind === 'book'" class="flex flex-col items-center gap-8 @book:flex-row @book:items-start @book:gap-14">
      <Skeleton class="aspect-2/3 w-44 shrink-0 rounded-cover @book:w-68" />
      <div class="flex w-full max-w-152 flex-col gap-3">
        <Skeleton class="h-9 w-3/4" />
        <Skeleton class="h-6 w-1/2" />
        <Skeleton class="mt-4 h-control-md w-48" />
        <Skeleton class="mt-4 h-4 w-full" />
        <Skeleton class="h-4 w-full" />
        <Skeleton class="h-4 w-2/3" />
      </div>
    </div>

    <div v-else-if="kind === 'now'" class="flex flex-col gap-5">
      <div class="now items-end gap-5 md:gap-10">
        <Skeleton class="aspect-2/3 w-full rounded-cover" />
        <div class="flex min-w-0 flex-col gap-3.5 pb-1 md:gap-5 md:pb-2">
          <div class="flex flex-col gap-1.5">
            <Skeleton class="h-7 w-3/4 md:h-10" />
            <Skeleton class="h-6 w-1/2" />
          </div>
          <div class="flex flex-col gap-2">
            <Skeleton class="h-5 w-full md:w-2/3" />
            <Skeleton class="h-1.5 w-full rounded-full" />
          </div>
          <Skeleton class="hidden h-control-md w-60 md:block" />
        </div>
      </div>
      <Skeleton class="h-control-md w-full md:hidden" />
    </div>

    <div v-else class="flex flex-col gap-3">
      <Skeleton v-for="i in Math.min(count, 6)" :key="i" class="h-4" :class="i % 3 === 0 ? 'w-2/3' : 'w-full'" />
    </div>
  </div>
</template>

<style scoped>
/* Home's opening block (NowReading's grid: change both together). */
.now {
  display: grid;
  grid-template-columns: 7.5rem minmax(0, 1fr);
}

@media (width >= 48rem) {
  .now {
    grid-template-columns: 11rem minmax(0, 36rem);
  }
}
</style>
