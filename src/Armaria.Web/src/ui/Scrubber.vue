<script setup>
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import { SliderRange, SliderRoot, SliderThumb, SliderTrack } from 'reka-ui';

// Dragging through a book (the reader's bottom bar): a thin track filled to `value` (0-1),
// ticks at `ticks` (fractions; left out where they'd be closer than 8 px), and a thumb with
// a 44 px touch area. While dragging, or after a key, a label over the thumb shows where it
// would land (`preview(fraction)` -> { title, detail, image }); nothing moves until the drag
// ends, or half a second after the keys stop, when `commit` gets the fraction.
// `image` ({ src, width, height }, a comic's page) shows above the text at a fixed height,
// its frame sized from width / height; one picture loads at a time, the latest wanted, and
// the last one stays until the next has loaded (or while `src` is still null: the caller
// is fetching it), so a fast drag never piles up requests.
// `dir` rtl (right-to-left books and comics): the fill and the thumb start at the right.
// Keys: ← → (and ↑ ↓) 1% (← forward when rtl), Page Up / Page Down to the previous / next
// tick, Home / End.
const props = defineProps({
  value: { type: Number, default: 0 },
  ticks: { type: Array, default: () => [] },
  label: { type: String, required: true },
  preview: { type: Function, required: true },
  // How the value is read out ("34%, Chapter 7").
  valueText: { type: Function, default: null },
  dir: { type: String, default: 'ltr' },
});
const emit = defineEmits(['commit']);

// The slider works in tenths of a percent.
const steps = 1000;
const draft = ref(null);
const dragging = ref(false);
const keying = ref(false);
let keyTimer = 0;
let settleTimer = 0;

const shown = computed(() => draft.value ?? props.value);
const values = computed({
  get: () => [Math.round(shown.value * steps)],
  set: (list) => (draft.value = list[0] / steps),
});
const showLabel = computed(() => (dragging.value || keying.value) && draft.value !== null);
const label = computed(() => (showLabel.value ? props.preview(draft.value) : null));
const thumbText = computed(() => (props.valueText ? props.valueText(shown.value) : undefined));
const rtl = computed(() => props.dir === 'rtl');
// Where along the track (from the left) a fraction sits.
const along = (fraction) => (rtl.value ? 1 - fraction : fraction);

// The preview's picture: one request at a time, always the latest wanted.
const image = computed(() => label.value?.image ?? null);
const imageSrc = ref(null);
let imageLoading = false;
watch(
  () => (image.value ? image.value.src || '' : null),
  (src) => {
    if (src === null) {
      imageSrc.value = null;
      imageLoading = false;
    } else if (src && !imageLoading && src !== imageSrc.value) {
      imageLoading = true;
      imageSrc.value = src;
    }
  },
);
function imageSettled() {
  imageLoading = false;
  const wanted = image.value?.src ?? null;
  if (wanted && wanted !== imageSrc.value) {
    imageLoading = true;
    imageSrc.value = wanted;
  }
}
// 10rem tall, as wide as the page's shape says (a spread about twice a page), at most 16rem.
const imageStyle = computed(() => {
  const { width, height } = image.value ?? {};
  return { aspectRatio: width && height ? `${width} / ${height}` : '2 / 3' };
});

// Once the jump lands (the value moves), the thumb follows the book again.
watch(
  () => props.value,
  () => {
    if (!dragging.value && !keying.value) {
      draft.value = null;
    }
  },
);

function commit(fraction) {
  emit('commit', fraction);
  // The jump may not move the value (the same page): let go anyway.
  clearTimeout(settleTimer);
  settleTimer = setTimeout(() => {
    if (!dragging.value && !keying.value) {
      draft.value = null;
    }
  }, 1500);
}

function onCommit() {
  if (dragging.value) {
    dragging.value = false;
    commit(draft.value ?? props.value);
  }
}

function onKey(event) {
  const now = shown.value;
  const next = keyTarget(event.key, now);
  if (next === null) {
    return;
  }
  event.preventDefault();
  event.stopPropagation();
  draft.value = Math.min(1, Math.max(0, next));
  keying.value = true;
  clearTimeout(keyTimer);
  keyTimer = setTimeout(() => {
    keying.value = false;
    commit(draft.value);
  }, 500);
}

function keyTarget(key, now) {
  switch (key) {
    case 'ArrowRight':
      return now + (rtl.value ? -0.01 : 0.01);
    case 'ArrowLeft':
      return now + (rtl.value ? 0.01 : -0.01);
    case 'ArrowUp':
      return now + 0.01;
    case 'ArrowDown':
      return now - 0.01;
    case 'PageDown':
      return props.ticks.find((t) => t > now + 0.0005) ?? 1;
    case 'PageUp':
      return [...props.ticks].reverse().find((t) => t < now - 0.0005) ?? 0;
    case 'Home':
      return 0;
    case 'End':
      return 1;
    default:
      return null;
  }
}

// Ticks kept at least 8 px apart, measured on the track.
const root = ref(null);
const width = ref(0);
const observer = new ResizeObserver(([entry]) => (width.value = entry.contentRect.width));
watch(root, (el, old) => {
  if (old?.$el) {
    observer.unobserve(old.$el);
  }
  if (el?.$el) {
    observer.observe(el.$el);
  }
});
onBeforeUnmount(() => {
  observer.disconnect();
  clearTimeout(keyTimer);
  clearTimeout(settleTimer);
});

const shownTicks = computed(() => {
  const gap = width.value ? 8 / width.value : 1;
  const kept = [];
  for (const tick of [...props.ticks].sort((a, b) => a - b)) {
    if (tick > gap && tick < 1 - gap && (!kept.length || tick - kept[kept.length - 1] >= gap)) {
      kept.push(tick);
    }
  }
  return kept;
});
</script>

<template>
  <div class="relative">
    <!-- Anchored by its share: its left edge at the start, its right edge at the end. -->
    <div
      v-if="label"
      class="pointer-events-none absolute bottom-full mb-1 flex max-w-[min(18rem,100%)] flex-col gap-2 rounded-card bg-surface px-3 py-2 text-on-surface shadow-lg ring-1 ring-popover-edge"
      :style="{ left: `${along(shown) * 100}%`, transform: `translateX(${-along(shown) * 100}%)` }"
      aria-hidden="true"
    >
      <div v-if="image" class="h-40 max-w-64 self-center overflow-hidden rounded-cover bg-track" :style="imageStyle">
        <img v-if="imageSrc" :src="imageSrc" alt="" class="size-full object-contain" @load="imageSettled" @error="imageSettled" />
      </div>
      <div class="flex min-w-0 flex-col">
        <span class="text-label ellipsis">{{ label.title }}</span>
        <span v-if="label.detail" class="text-secondary">{{ label.detail }}</span>
      </div>
    </div>
    <SliderRoot
      ref="root"
      v-model="values"
      :min="0"
      :max="steps"
      :step="1"
      :dir="dir"
      class="relative flex h-11 w-full touch-none items-center select-none"
      @pointerdown="dragging = true"
      @value-commit="onCommit"
      @keydown.capture="onKey"
    >
      <SliderTrack class="relative h-1 grow rounded-full bg-track">
        <span
          v-for="tick in shownTicks"
          :key="tick"
          class="absolute top-1/2 h-2.5 w-0.25 -translate-y-1/2 bg-on-frame-muted opacity-60"
          :style="{ left: `${along(tick) * 100}%` }"
          aria-hidden="true"
        />
        <SliderRange class="absolute h-full rounded-full bg-button" />
      </SliderTrack>
      <SliderThumb
        :aria-label="props.label"
        :aria-valuetext="thumbText"
        class="block size-4 rounded-full bg-button shadow-md before:absolute before:-inset-3.5 before:content-['']"
      />
    </SliderRoot>
  </div>
</template>
