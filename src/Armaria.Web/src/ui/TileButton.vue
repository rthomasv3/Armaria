<script setup>
import Icon from './Icon.vue';

// A button shaped like a CoverChoice, to sit in the same grid: an icon in a 2:3 slot
// and a label under it (Change cover's Upload).
defineProps({
  icon: { type: [Object, Function], required: true },
  label: { type: String, required: true },
});
</script>

<template>
  <button
    type="button"
    class="group flex min-w-0 flex-col gap-2 rounded-card p-2 text-center transition-colors duration-fast ease-standard select-none hover:bg-control"
  >
    <span class="grid aspect-2/3 place-items-center rounded-cover bg-control text-heading text-on-frame-muted transition-colors duration-fast ease-standard group-hover:bg-control-hover group-hover:text-on-surface">
      <Icon :icon="icon" />
    </span>
    <span class="text-secondary">{{ label }}</span>
  </button>
</template>
