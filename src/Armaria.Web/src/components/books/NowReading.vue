<script setup>
import { computed } from 'vue';
import IconBookOpen from '~icons/lucide/book-open';
import IconEllipsisVertical from '~icons/lucide/ellipsis-vertical';
import BookCover from '@/ui/BookCover.vue';
import Button from '@/ui/Button.vue';
import IconButton from '@/ui/IconButton.vue';
import Menu from '@/ui/Menu.vue';
import ProgressBar from '@/ui/ProgressBar.vue';
import BookMenuItems from './BookMenuItems.vue';
import { lastReadText, percentText, timeLeftText } from './reading.js';

// Home's opening block: the book read most recently. Large cover and title (both open
// the book page), the author
// in italic, "34% · 3 h 10 min left · Last read yesterday on Kobo" over a bar, Continue
// reading and a ⋮ (time left once the book has been opened in the web reader).
// Only what the server has: no chapter name (KOReader doesn't send one). The percentage
// and last read are the edition read last; the line has no percentage (and no bar) until
// there is one (a MOBI / AZW3 file never opened in the web reader). Home loads the place
// with the book, so the block draws whole, never growing a line after it appears; its
// skeleton is LoadingState's `now`, the same shape.
const props = defineProps({
  // A book summary (listBooks' shape).
  book: { type: Object, required: true },
  // Its latest position (api/progress.js' shape), or null.
  place: { type: Object, default: null },
});

const latest = computed(() => props.place);
const line = computed(() => {
  if (!latest.value) {
    return null;
  }
  return [percentText(latest.value.totalProgression), timeLeftText(latest.value), lastReadText(latest.value)].filter(Boolean).join(' · ');
});

const bookLink = computed(() => `/books/${props.book.id}`);
const readLink = computed(() => ({ name: 'read', params: { bookId: props.book.id } }));
const cover = computed(() => (props.book.coverUrl ? { src: props.book.coverUrl, width: props.book.coverWidth, height: props.book.coverHeight } : {}));
const author = computed(() => props.book.authors.join(', ') || null);
</script>

<template>
  <section class="flex flex-col gap-5" aria-label="Now reading">
    <div class="now items-end gap-5 md:gap-10">
      <RouterLink :to="bookLink" tabindex="-1" aria-hidden="true">
        <BookCover :src="cover.src" :width="cover.width" :height="cover.height" :title="book.title" :author="author" eager />
      </RouterLink>
      <div class="flex min-w-0 flex-col gap-3.5 pb-1 md:gap-5 md:pb-2">
        <div class="flex flex-col gap-1.5">
          <h2 class="text-title">
            <RouterLink :to="bookLink" class="hover:underline">{{ book.title }}</RouterLink>
          </h2>
          <p v-if="author" class="text-subtitle">{{ author }}</p>
        </div>
        <div v-if="line" class="flex flex-col gap-2">
          <p class="text-body text-on-surface-muted">{{ line }}</p>
          <ProgressBar v-if="latest.totalProgression !== null" :value="latest.totalProgression" />
        </div>
        <div class="hidden items-center gap-2 md:flex">
          <Button variant="primary" :icon="IconBookOpen" :to="readLink">Continue reading</Button>
          <Menu>
            <template #trigger>
              <IconButton :icon="IconEllipsisVertical" label="More" variant="secondary" />
            </template>
            <BookMenuItems :book-id="book.id" :status="book.status" />
          </Menu>
        </div>
      </div>
    </div>
    <!-- Phones: the buttons under the block, Continue reading across the width. -->
    <div class="flex items-center gap-2 md:hidden">
      <Button class="flex-1" variant="primary" :icon="IconBookOpen" :to="readLink">Continue reading</Button>
      <Menu>
        <template #trigger>
          <IconButton :icon="IconEllipsisVertical" label="More" variant="secondary" />
        </template>
        <BookMenuItems :book-id="book.id" :status="book.status" />
      </Menu>
    </div>
  </section>
</template>

<style scoped>
/* The cover beside the text, both on the same bottom line (the mockup's proportions).
   LoadingState's `now` skeleton has the same grid: change both together. */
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
