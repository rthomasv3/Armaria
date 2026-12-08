<script setup>
import { computed } from 'vue';
import { SliderRange, SliderRoot, SliderThumb, SliderTrack } from 'reka-ui';

// A value along a range (the reader's warm tint): `v-model` (a number), `min`, `max`,
// `step`, `label` (its accessible name; the row beside it shows the visible one).
const model = defineModel({ type: Number, default: 0 });

defineProps({
  min: { type: Number, default: 0 },
  max: { type: Number, default: 100 },
  step: { type: Number, default: 1 },
  label: { type: String, required: true },
  // How the value is read out ("35%"); the number itself without one.
  valueText: { type: Function, default: null },
});

const values = computed({
  get: () => [model.value],
  set: (list) => (model.value = list[0]),
});
</script>

<template>
  <SliderRoot v-model="values" :min="min" :max="max" :step="step" class="relative flex h-control-md w-full touch-none items-center select-none">
    <SliderTrack class="relative h-1 grow rounded-full bg-track">
      <SliderRange class="absolute h-full rounded-full bg-button" />
    </SliderTrack>
    <SliderThumb
      :aria-label="label"
      :aria-valuetext="valueText ? valueText(model) : undefined"
      class="block size-5 rounded-full bg-button shadow-md before:absolute before:-inset-3 before:content-['']"
    />
  </SliderRoot>
</template>
