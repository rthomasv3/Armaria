<script setup>
import { computed } from 'vue';

// Reading progress as a bar (Home's "now reading" block, the book page's progress card):
// `value` 0..1 in the accent color, or `finished`, a full bar in the success color.
// `label` is its accessible name ("Progress", "Finished").
const props = defineProps({
  value: { type: Number, default: 0 },
  finished: { type: Boolean, default: false },
  label: { type: String, default: 'Progress' },
});

const percent = computed(() => (props.finished ? 100 : Math.round(Math.min(Math.max(props.value ?? 0, 0), 1) * 100)));
</script>

<template>
  <div
    class="h-1.5 w-full overflow-hidden rounded-full bg-track"
    role="progressbar"
    :aria-valuenow="percent"
    aria-valuemin="0"
    aria-valuemax="100"
    :aria-label="label"
  >
    <div class="h-full rounded-full" :class="finished ? 'bg-success' : 'bg-accent'" :style="{ width: `${percent}%` }" />
  </div>
</template>
