<script setup>
import { computed, ref, watch } from 'vue';
import IconArrowDownToLine from '~icons/lucide/arrow-down-to-line';
import { defaultCoverRatio } from './book.js';

// A cover in a 2:3 slot, so rows line up. The art keeps its own shape (from the
// server's cover dimensions), fitted inside and bottom-aligned, so the progress bar
// and series number sit on the art itself. No cover (or one that fails to load):
// a placeholder with the title and author in the same shape. The default slot is laid
// over the art (positioned against it). Images send no Referer: Identify and Change
// cover show Open Library's previews straight from its site, which needn't learn the
// server's address.
const props = defineProps({
  src: { type: String, default: null },
  width: { type: Number, default: null },
  height: { type: Number, default: null },
  title: { type: String, required: true },
  author: { type: String, default: null },
  // 0..1 while reading; null when not started. `finished` shows a full bar.
  progress: { type: Number, default: null },
  finished: { type: Boolean, default: false },
  // Shown only in a series context (filtered or grouped by series).
  seriesNumber: { type: [String, Number], default: null },
  // Downloaded to this device: a small mark at the bottom right (the series number takes
  // the left, a card's ⋮ the top right).
  downloaded: { type: Boolean, default: false },
  // Covers on screen at first paint (the book page) load eagerly.
  eager: { type: Boolean, default: false },
});

const failed = ref(false);
watch(() => props.src, () => (failed.value = false));

const showArt = computed(() => props.src && !failed.value);
const ratio = computed(() =>
  showArt.value && props.width > 0 && props.height > 0 ? props.width / props.height : defaultCoverRatio,
);
const barWidth = computed(() => (props.finished ? 100 : Math.round(Math.min(Math.max(props.progress ?? 0, 0), 1) * 100)));
const showBar = computed(() => props.finished || props.progress !== null);
</script>

<template>
  <div class="cover flex aspect-2/3 items-end justify-center">
    <div class="art relative" :style="{ '--ratio': ratio }">
      <img
        v-if="showArt"
        :src="src"
        alt=""
        :loading="eager ? 'eager' : 'lazy'"
        decoding="async"
        draggable="false"
        referrerpolicy="no-referrer"
        class="block size-full rounded-cover object-cover"
        @error="failed = true"
      />
      <div
        v-else
        class="flex size-full flex-col justify-center gap-2 overflow-hidden rounded-cover bg-nav-active p-[8cqw] text-center"
        aria-hidden="true"
      >
        <span class="line-clamp-5 text-[max(0.75rem,9cqw)] leading-tight font-semibold text-balance">{{ title }}</span>
        <span v-if="author" class="line-clamp-2 text-[max(0.625rem,7cqw)] leading-tight text-on-surface-muted italic">{{ author }}</span>
      </div>

      <span
        v-if="seriesNumber !== null && seriesNumber !== ''"
        class="absolute bottom-1.5 left-1.5 rounded-cover bg-cover-wash px-1.5 text-sm leading-normal font-semibold text-on-cover-wash"
      >
        #{{ seriesNumber }}
      </span>

      <span
        v-if="downloaded"
        class="absolute right-1.5 bottom-1.5 grid size-6 place-items-center rounded-full bg-cover-wash text-sm text-on-cover-wash"
        role="img"
        aria-label="Downloaded"
      >
        <IconArrowDownToLine />
      </span>

      <div
        v-if="showBar"
        class="absolute inset-x-0 -bottom-2 h-0.75 overflow-hidden rounded-full bg-track"
        role="progressbar"
        :aria-valuenow="barWidth"
        aria-valuemin="0"
        aria-valuemax="100"
        :aria-label="finished ? 'Finished' : 'Progress'"
      >
        <div class="h-full" :class="finished ? 'bg-success' : 'bg-accent'" :style="{ width: `${barWidth}%` }" />
      </div>

      <!-- Anything placed on the art (a card's ⋮ button). -->
      <slot />
    </div>
  </div>
</template>

<style scoped>
/* The slot is a size container, so the art can be as large as fits its own shape. */
.cover {
  container-type: size;
}

.art {
  width: min(100cqw, 100cqh * var(--ratio));
  aspect-ratio: var(--ratio);
}

.art > img,
.art > div:first-child {
  box-shadow:
    0 0 0 0.0625rem var(--color-cover-edge),
    0 0.25rem 0.75rem var(--color-cover-shadow);
}
</style>
