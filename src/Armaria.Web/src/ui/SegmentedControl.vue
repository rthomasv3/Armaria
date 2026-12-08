<script setup>
import { RadioGroupItem, RadioGroupRoot } from 'reka-ui';

// One of a few short options side by side in one control (the reader's line spacing,
// margins, alignment, layout): `v-model`, `options` [{ value, label }], `label` (its
// accessible name), `fill` (the container's whole width; otherwise it fits its labels).
// Arrow keys move between them, like radio buttons. A segment never gets narrower than its
// label, and each keeps room for its label in bold (the pick), so picking one moves nothing.
// `disabled`: shown faded with its value, nothing to pick (a comic's own reading direction).
const model = defineModel({ type: String, default: null });

defineProps({
  options: { type: Array, required: true },
  label: { type: String, required: true },
  fill: { type: Boolean, default: false },
  disabled: { type: Boolean, default: false },
});
</script>

<template>
  <RadioGroupRoot
    v-model="model"
    :aria-label="label"
    :disabled="disabled"
    orientation="horizontal"
    class="flex h-control-md gap-0.5 rounded-control bg-control p-0.5"
    :class="[fill ? 'w-full' : 'w-fit', { 'opacity-40': disabled }]"
  >
    <RadioGroupItem
      v-for="option in options"
      :key="option.value"
      :value="option.value"
      class="group grid flex-1 place-items-center rounded-control px-2.5 text-body whitespace-nowrap text-on-surface transition-colors duration-fast ease-standard enabled:hover:bg-control-hover data-[state=checked]:bg-raised data-[state=checked]:shadow-sm"
    >
      <span class="invisible col-start-1 row-start-1 font-semibold" aria-hidden="true">{{ option.label }}</span>
      <span class="col-start-1 row-start-1 group-data-[state=checked]:font-semibold">{{ option.label }}</span>
    </RadioGroupItem>
  </RadioGroupRoot>
</template>
