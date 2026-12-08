<script setup>
import { RadioGroupItem, RadioGroupRoot } from 'reka-ui';

// Pick one of a few color themes, each shown as a round "Aa" in its own colors (the
// reader's reading themes): `v-model`, `options` [{ value, label, scope }], `label` (its
// accessible name). `scope` is the class that sets a theme's tokens (theme.css'
// `reading-sepia`...), so a swatch is drawn with that theme's page and text colors while
// the ring marking the pick is in the colors around it.
const model = defineModel({ type: String, default: null });

defineProps({
  options: { type: Array, required: true },
  label: { type: String, required: true },
});
</script>

<template>
  <RadioGroupRoot v-model="model" :aria-label="label" orientation="horizontal" class="flex flex-wrap gap-3">
    <RadioGroupItem
      v-for="option in options"
      :key="option.value"
      :value="option.value"
      :aria-label="option.label"
      class="group size-12 shrink-0 rounded-full p-0.5 ring-accent data-[state=checked]:ring-2"
    >
      <span :class="option.scope" class="block size-full rounded-full">
        <span class="grid size-full place-items-center rounded-full bg-surface text-label text-on-surface ring-1 ring-cover-edge ring-inset">
          Aa
        </span>
      </span>
    </RadioGroupItem>
  </RadioGroupRoot>
</template>
