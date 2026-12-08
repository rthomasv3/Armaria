<script setup>
import { RadioGroupRoot } from 'reka-ui';

// Pick one of several large options (CoverChoice tiles, ResultChoice rows), like radio
// buttons: the arrow keys move between them, Tab leaves the group. The caller lays the
// options out (a class on the group: a grid, a column). `label` names the group.
const model = defineModel({ type: [String, Number], default: null });

defineProps({
  label: { type: String, required: true },
});
</script>

<template>
  <RadioGroupRoot v-model="model" :aria-label="label" loop>
    <slot />
  </RadioGroupRoot>
</template>
