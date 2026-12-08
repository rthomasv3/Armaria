<script setup>
import { ref } from 'vue';
import { RouterLink } from 'vue-router';
import IconEllipsisVertical from '~icons/lucide/ellipsis-vertical';
import BookCover from './BookCover.vue';
import ContextMenu from './ContextMenu.vue';
import Icon from './Icon.vue';
import Menu from './Menu.vue';
import Tooltip from './Tooltip.vue';

// A book in a grid or row: the cover, a one-line title and a one-line author.
// The title is a real link to the book page, stretched over the whole card. Nothing
// moves on hover: the title underlines and, with a mouse, a ⋮ appears on the art
// (also on keyboard focus). The same actions (#menu slot, MenuItems) open on
// right-click and, on touch, on long-press.
const props = defineProps({
  to: { type: [String, Object], required: true },
  title: { type: String, required: true },
  author: { type: String, default: null },
  cover: { type: Object, default: null }, // { src, width, height }
  progress: { type: Number, default: null },
  finished: { type: Boolean, default: false },
  seriesNumber: { type: [String, Number], default: null },
  // Downloaded to this device (the cover's mark).
  downloaded: { type: Boolean, default: false },
});

const titleEl = ref(null);
const titleCut = ref(false);
const menuOpen = ref(false);

// The tooltip shows the full title only when it's cut off.
function measureTitle() {
  const el = titleEl.value?.$el ?? titleEl.value;
  titleCut.value = Boolean(el) && el.scrollWidth > el.clientWidth;
}
</script>

<template>
  <ContextMenu :disabled="!$slots.menu">
    <div
      class="book-card group relative flex min-w-0 flex-col gap-4 rounded-cover outline-offset-4 has-[a:focus-visible]:outline-2 has-[a:focus-visible]:outline-accent"
    >
      <BookCover
        :src="cover?.src"
        :width="cover?.width"
        :height="cover?.height"
        :title="title"
        :author="author"
        :progress="progress"
        :finished="finished"
        :series-number="seriesNumber"
        :downloaded="downloaded"
      >
        <div
          v-if="$slots.menu"
          class="absolute top-1.5 right-1.5 z-10 hidden pointer-fine:group-hover:block pointer-fine:group-has-[a:focus-visible]:block"
          :class="menuOpen ? 'block!' : ''"
        >
          <Menu v-model:open="menuOpen">
            <template #trigger>
              <button
                type="button"
                class="grid size-8 place-items-center rounded-full bg-cover-wash text-on-cover-wash"
                :aria-label="`More for ${title}`"
              >
                <Icon :icon="IconEllipsisVertical" />
              </button>
            </template>
            <slot name="menu" />
          </Menu>
        </div>
      </BookCover>

      <div class="flex min-w-0 flex-col gap-0.5">
        <Tooltip :text="title" :disabled="!titleCut">
          <RouterLink
            ref="titleEl"
            :to="to"
            class="ellipsis text-label decoration-[0.06em] underline-offset-[0.18em] outline-none after:absolute after:inset-0 pointer-fine:group-hover:underline"
            @pointerenter="measureTitle"
            @focus="measureTitle"
          >
            {{ title }}
          </RouterLink>
        </Tooltip>
        <!-- The line is kept without an author, so every card in a grid is the same height. -->
        <span class="min-h-lh ellipsis text-secondary">{{ author }}</span>
      </div>
    </div>

    <template #menu>
      <slot name="menu" />
    </template>
  </ContextMenu>
</template>

<style scoped>
/* Long-press opens the menu, not the browser's image callout or a text selection. */
.book-card {
  -webkit-touch-callout: none;
  user-select: none;
}
</style>
