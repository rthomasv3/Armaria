<script setup>
import IconMinus from '~icons/lucide/minus';
import IconPlus from '~icons/lucide/plus';
import Icon from './Icon.vue';

import { computed } from 'vue';

// A number changed a step at a time with − and + (the reader's text size): `v-model`,
// `min`, `max`, `step`, `format` (how the value shows: "120%"), `label` (its accessible
// name), `decrease` / `increase` (the buttons' names). The ends disable their button.
// `steps` (a sorted list) replaces min / max / step: − and + go to the next value in it, from
// wherever the value is (the PDF reader's zoom, which a pinch can leave between steps).
const model = defineModel({ type: Number, default: 0 });

const props = defineProps({
  min: { type: Number, default: 0 },
  max: { type: Number, default: 100 },
  step: { type: Number, default: 1 },
  steps: { type: Array, default: null },
  format: { type: Function, default: (value) => String(value) },
  label: { type: String, required: true },
  decrease: { type: String, default: 'Decrease' },
  increase: { type: String, default: 'Increase' },
});

const lower = computed(() => (props.steps ? ([...props.steps].reverse().find((s) => s < model.value - 0.001) ?? null) : null));
const higher = computed(() => (props.steps ? (props.steps.find((s) => s > model.value + 0.001) ?? null) : null));
const atMin = computed(() => (props.steps ? lower.value === null : model.value <= props.min));
const atMax = computed(() => (props.steps ? higher.value === null : model.value >= props.max));

function change(dir) {
  if (props.steps) {
    const next = dir > 0 ? higher.value : lower.value;
    if (next !== null) {
      model.value = next;
    }
  } else {
    model.value = Math.min(props.max, Math.max(props.min, model.value + dir * props.step));
  }
}
</script>

<template>
  <div role="group" :aria-label="label" class="inline-flex h-control-md shrink-0 items-center rounded-control bg-control">
    <button
      type="button"
      :aria-label="decrease"
      :disabled="atMin"
      class="grid h-full w-11 place-items-center rounded-control text-body text-on-surface transition-colors duration-fast ease-standard hover:bg-control-hover disabled:cursor-default disabled:opacity-40 disabled:hover:bg-transparent"
      @click="change(-1)"
    >
      <Icon :icon="IconMinus" />
    </button>
    <output aria-live="polite" class="min-w-14 text-center text-body text-on-frame-muted tabular-nums">{{ format(model) }}</output>
    <button
      type="button"
      :aria-label="increase"
      :disabled="atMax"
      class="grid h-full w-11 place-items-center rounded-control text-body text-on-surface transition-colors duration-fast ease-standard hover:bg-control-hover disabled:cursor-default disabled:opacity-40 disabled:hover:bg-transparent"
      @click="change(1)"
    >
      <Icon :icon="IconPlus" />
    </button>
  </div>
</template>
