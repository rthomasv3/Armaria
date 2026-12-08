<script setup>
import { TooltipContent, TooltipPortal, TooltipRoot, TooltipTrigger } from 'reka-ui';

// A short label shown on hover or keyboard focus. The default slot is the trigger
// (one element, which receives the trigger's attributes).
defineProps({
  text: { type: String, required: true },
  side: { type: String, default: 'top' },
  disabled: { type: Boolean, default: false },
});
</script>

<template>
  <TooltipRoot :disabled="disabled">
    <TooltipTrigger as-child>
      <slot />
    </TooltipTrigger>
    <TooltipPortal>
      <TooltipContent
        :side="side"
        :side-offset="6"
        class="z-50 max-w-xs rounded-control bg-tooltip px-2 py-1 text-sm text-on-tooltip shadow-md select-none"
      >
        {{ text }}
      </TooltipContent>
    </TooltipPortal>
  </TooltipRoot>
</template>
