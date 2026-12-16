<script setup>
import { nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import IconChevronLeft from '~icons/lucide/chevron-left';
import IconChevronRight from '~icons/lucide/chevron-right';
import { bookRowClasses } from './book.js';
import IconButton from './IconButton.vue';
import Section from './Section.vue';

// A Home row: a heading and one line of cards that scrolls sideways. Touch swipes it;
// with a mouse, arrow buttons at the right of the heading page it by its visible width
// (whole cards), disabled at either end and hidden when everything fits. The cards are
// the default slot (BookCards, or LoadingState-style skeletons).
// `loading`: a row that hasn't arrived (skeleton cards in the slot). Which row it will be
// isn't known, so the heading is a bar and the arrows are out of sight, their room kept.
const props = defineProps({
  title: { type: String, default: null },
  loading: { type: Boolean, default: false },
  // Changes when the cards do (their count), so the arrows are checked again.
  items: { type: Number, default: 0 },
});

const scroller = ref(null);
const overflows = ref(false);
const atStart = ref(true);
const atEnd = ref(true);

function check() {
  const el = scroller.value;
  if (!el) {
    return;
  }
  const max = el.scrollWidth - el.clientWidth;
  overflows.value = max > 1;
  atStart.value = el.scrollLeft <= 1;
  atEnd.value = el.scrollLeft >= max - 1;
}

// One card's width plus the gap, from where the first two cards sit.
function pitch(el) {
  const [first, second] = el.children;
  return first && second ? second.offsetLeft - first.offsetLeft : el.clientWidth;
}

const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');

function page(direction) {
  const el = scroller.value;
  const step = pitch(el);
  const style = getComputedStyle(el);
  const visible = el.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight);
  const perPage = Math.max(1, Math.floor((visible + step - (el.children[0]?.offsetWidth ?? step)) / step));
  const target = Math.round(el.scrollLeft / step + direction * perPage) * step;
  el.scrollTo({ left: target, behavior: reducedMotion.matches ? 'auto' : 'smooth' });
}

let resizeObserver = null;
onMounted(() => {
  check();
  resizeObserver = new ResizeObserver(check);
  resizeObserver.observe(scroller.value);
});

onBeforeUnmount(() => resizeObserver?.disconnect());

watch(
  () => props.items,
  async () => {
    await nextTick();
    check();
  },
);
</script>

<template>
  <Section :title="title" :loading="loading">
    <template #actions>
      <!-- Kept (invisible) when everything fits, so a row is the same height either way and
           Home's skeleton rows line up with the real ones. -->
      <div class="hidden items-center gap-1.5 pointer-fine:flex" :class="overflows && !loading ? '' : 'invisible'">
        <IconButton :icon="IconChevronLeft" :label="`Back in ${title}`" variant="secondary" round size="sm" :disabled="atStart" @click="page(-1)" />
        <IconButton :icon="IconChevronRight" :label="`More in ${title}`" variant="secondary" round size="sm" :disabled="atEnd" @click="page(1)" />
      </div>
    </template>
    <!-- The row's own scrollbar is hidden; cards are links, so Tab scrolls it too. -->
    <div ref="scroller" :class="bookRowClasses" class="row" @scroll.passive="check">
      <slot />
    </div>
  </Section>
</template>

<style scoped>
/* Room for the covers' shadows and the focus ring, which the row's overflow would
   otherwise cut off; the cards still line up with the page's edges. */
.row {
  padding: 0.5rem 0.75rem 0.75rem;
  margin: -0.5rem -0.75rem -0.75rem;
  scroll-padding-inline: 0.75rem;
}
</style>
