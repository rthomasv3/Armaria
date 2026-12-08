<script setup>
import { computed } from 'vue';
import { RouterLink } from 'vue-router';
import BookCover from './BookCover.vue';

// A library on the Libraries page: a few of its newest covers fanned out, its name and
// how many books (or comics) it has. The name is a real link, stretched over the card;
// nothing moves on hover, the name underlines.
const props = defineProps({
  to: { type: [String, Object], required: true },
  name: { type: String, required: true },
  // books | comics: says what the count is of.
  type: { type: String, default: 'books' },
  count: { type: Number, default: 0 },
  covers: { type: Array, default: () => [] }, // up to four cover URLs, newest first
});

const shown = computed(() => props.covers.slice(0, 4));

const countText = computed(() => {
  const comics = props.type.toLowerCase() === 'comics';
  const noun = comics ? (props.count === 1 ? 'comic' : 'comics') : props.count === 1 ? 'book' : 'books';
  return `${props.count.toLocaleString()} ${noun}`;
});
</script>

<template>
  <div
    class="group relative flex min-w-0 flex-col gap-4 rounded-cover outline-offset-4 has-[a:focus-visible]:outline-2 has-[a:focus-visible]:outline-accent"
  >
    <!-- The newest cover in front; an empty library shows one placeholder with its name. -->
    <div class="fan" aria-hidden="true">
      <div v-for="(src, i) in shown" :key="src" class="slot" :style="{ '--i': i, zIndex: shown.length - i }">
        <BookCover :src="src" :title="name" />
      </div>
      <div v-if="shown.length === 0" class="slot" style="--i: 0">
        <BookCover :title="name" />
      </div>
    </div>

    <div class="flex min-w-0 flex-col gap-0.5">
      <RouterLink
        :to="to"
        class="ellipsis text-label decoration-[0.06em] underline-offset-[0.18em] outline-none after:absolute after:inset-0 pointer-fine:group-hover:underline"
      >
        {{ name }}
      </RouterLink>
      <span class="ellipsis text-secondary">{{ countText }}</span>
    </div>
  </div>
</template>

<style scoped>
/* Four 2:3 slots, each overlapping the one before by a third: a slot is 1 / (1 + 3 × 2/3)
   of the width. The height is set by the slots, so every card is the same height. */
.fan {
  --slot: calc(100% / 3);
  position: relative;
  aspect-ratio: 3 / 1.5;
  /* The covers' stacking order stays inside the fan, under the name's stretched link. */
  isolation: isolate;
  -webkit-touch-callout: none;
  user-select: none;
}

.slot {
  position: absolute;
  bottom: 0;
  left: calc(var(--i) * var(--slot) * 2 / 3);
  width: var(--slot);
}
</style>
