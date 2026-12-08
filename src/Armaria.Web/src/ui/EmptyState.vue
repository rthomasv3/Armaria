<script setup>
import Icon from './Icon.vue';

// Nothing to show yet, and what to do about it (#action: a button).
defineProps({
  title: { type: String, required: true },
  message: { type: String, default: null },
  icon: { type: [Object, Function], default: null },
});
</script>

<template>
  <div class="flex flex-col items-center gap-4 px-4 py-16 text-center">
    <Icon v-if="icon" :icon="icon" class="size-10 text-on-surface-muted" />
    <div class="flex max-w-md flex-col gap-1.5">
      <p class="text-label">{{ title }}</p>
      <p v-if="message" class="text-body text-on-surface-muted">{{ message }}</p>
    </div>
    <div v-if="$slots.action" class="flex flex-wrap justify-center gap-2">
      <slot name="action" />
    </div>
  </div>
</template>
