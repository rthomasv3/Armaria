<script setup>
import { computed } from 'vue';

// A round button with a person's initial (the header's account menu trigger).
// `label` is its accessible name. It looks 2rem wide everywhere; on touch its tap
// area reaches the usual 44px.
const props = defineProps({
  name: { type: String, required: true },
  label: { type: String, required: true },
});

const initial = computed(() => (props.name.trim()[0] ?? '?').toLocaleUpperCase());
</script>

<template>
  <button
    type="button"
    :aria-label="label"
    class="relative grid size-8 shrink-0 place-items-center rounded-full bg-nav-active text-label text-on-surface transition-colors duration-fast ease-standard before:absolute before:-inset-1.5 hover:bg-control-hover"
  >
    {{ initial }}
  </button>
</template>
