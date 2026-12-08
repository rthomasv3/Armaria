<script setup>
import IconBook from '~icons/lucide/book';
import BookCover from './BookCover.vue';
import Highlight from './Highlight.vue';
import Icon from './Icon.vue';

// What one search result shows, inside the SearchDialog's row: a small cover (books) or
// an icon, the name on one line and a detail line under it, each with its match marked
// ([start, length], or null). A book with no cover gets a book icon: the cover
// placeholder's title can't be read at this size.
defineProps({
  title: { type: String, required: true },
  titleMatch: { type: Array, default: null },
  detail: { type: String, default: null },
  detailMatch: { type: Array, default: null },
  // A book: { src, width, height }, or {} for the placeholder.
  cover: { type: Object, default: null },
  icon: { type: [Object, Function], default: null },
});
</script>

<template>
  <div class="flex min-w-0 flex-1 items-center gap-3">
    <div class="grid w-7 shrink-0 place-items-center">
      <BookCover v-if="cover?.src" class="w-full" :src="cover.src" :width="cover.width" :height="cover.height" :title="title" />
      <span v-else-if="icon || cover" class="grid size-7 place-items-center rounded-full bg-control text-on-frame-muted">
        <Icon :icon="icon ?? IconBook" class="size-4" />
      </span>
    </div>
    <div class="flex min-w-0 flex-col">
      <Highlight class="ellipsis text-label" :text="title" :start="titleMatch?.[0] ?? 0" :length="titleMatch?.[1] ?? 0" />
      <Highlight
        v-if="detail"
        class="ellipsis text-secondary"
        :text="detail"
        :start="detailMatch?.[0] ?? 0"
        :length="detailMatch?.[1] ?? 0"
      />
    </div>
  </div>
</template>
