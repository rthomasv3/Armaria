<script setup>
// An icon component from ~icons/lucide/... or ~icons/armaria/..., sized from the text
// it sits in (1.25em, from the Vite config). Decorative unless it has a label.
defineProps({
  icon: { type: [Object, Function], required: true },
  label: { type: String, default: null },
});
</script>

<template>
  <component
    :is="icon"
    class="shrink-0"
    :aria-hidden="label ? undefined : 'true'"
    :aria-label="label ?? undefined"
    :role="label ? 'img' : undefined"
  />
</template>
