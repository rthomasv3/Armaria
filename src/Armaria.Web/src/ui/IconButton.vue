<script setup>
import { computed } from 'vue';
import { buttonVariants, controlSquare, isButtonVariant, isSize } from './controls.js';
import Icon from './Icon.vue';
import Tooltip from './Tooltip.vue';

defineOptions({ inheritAttrs: false });

// An icon-only button. `label` is required: it's the accessible name and the tooltip.
// `text` instead of an icon: a short mark set in type where the icon would be (the reader's
// "Aa"), semibold, its capitals about as tall as an icon. `filled`: the icon drawn solid, a
// toggle that's on (the reader's Bookmark on a bookmarked page; its label says what a press
// does).
const props = defineProps({
  icon: { type: [Object, Function], default: null },
  text: { type: String, default: null },
  label: { type: String, required: true },
  variant: { type: String, default: 'ghost', validator: isButtonVariant },
  size: { type: String, default: 'md', validator: isSize },
  round: { type: Boolean, default: false },
  type: { type: String, default: 'button' },
  disabled: { type: Boolean, default: false },
  tooltip: { type: Boolean, default: true },
  filled: { type: Boolean, default: false },
});

const classes = computed(() => [
  'inline-flex shrink-0 items-center justify-center text-body',
  'transition-colors duration-fast ease-standard disabled:cursor-default disabled:opacity-40',
  props.round ? 'rounded-full' : 'rounded-control',
  controlSquare[props.size],
  buttonVariants[props.variant],
]);
</script>

<template>
  <Tooltip :text="label" :disabled="!tooltip">
    <button :type="type" :class="classes" :disabled="disabled" :aria-label="label" v-bind="$attrs">
      <span v-if="text" class="text-[1.25rem] leading-none font-semibold tracking-tight" aria-hidden="true">{{ text }}</span>
      <Icon v-else :icon="icon" :class="filled ? '*:fill-current' : ''" />
    </button>
  </Tooltip>
</template>
