<script setup>
import { ref } from 'vue';
import Tooltip from './Tooltip.vue';

// A page's title on one line (cut off with an ellipsis, the full title in a tooltip),
// with #meta (a count) and #actions on its right. When both don't fit, they wrap under
// the title. #beside sits right after the title (a library's Upload), and stays whole
// when the title is cut off. An optional italic subtitle goes below: `subtitle`, or the #subtitle slot
// when it holds links ("by Brandon Sanderson").
defineProps({
  title: { type: String, required: true },
  subtitle: { type: String, default: null },
});

const titleEl = ref(null);
const titleCut = ref(false);

function measureTitle() {
  const el = titleEl.value;
  titleCut.value = Boolean(el) && el.scrollWidth > el.clientWidth;
}
</script>

<template>
  <header class="flex min-w-0 flex-col gap-1">
    <div class="flex flex-wrap items-baseline justify-between gap-x-6 gap-y-1">
      <div class="flex min-w-0 items-center gap-4">
        <Tooltip :text="title" :disabled="!titleCut">
          <h1 ref="titleEl" class="min-w-0 ellipsis text-title" @pointerenter="measureTitle">{{ title }}</h1>
        </Tooltip>
        <div v-if="$slots.beside" class="flex shrink-0 items-center gap-2">
          <slot name="beside" />
        </div>
      </div>
      <div v-if="$slots.meta || $slots.actions" class="flex items-baseline gap-4">
        <span v-if="$slots.meta" class="text-secondary"><slot name="meta" /></span>
        <div v-if="$slots.actions" class="flex flex-wrap items-center gap-2 self-center">
          <slot name="actions" />
        </div>
      </div>
    </div>
    <p v-if="subtitle || $slots.subtitle" class="text-subtitle"><slot name="subtitle">{{ subtitle }}</slot></p>
  </header>
</template>
