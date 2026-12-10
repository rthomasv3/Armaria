<script setup>
import IconLoader from '~icons/lucide/loader-circle';
import Icon from './Icon.vue';

// A turning circle for a wait with nothing to draw yet (the app before it knows who's signed
// in). A page that knows its shape uses LoadingState's skeletons instead. The caller centres
// it, and shows it only once the wait has lasted a moment, so a quick one doesn't flash.
defineProps({
  label: { type: String, default: 'Loading' },
});
</script>

<template>
  <div role="status" class="text-heading text-on-surface-muted">
    <Icon :icon="IconLoader" :label="label" class="animate-spin" />
  </div>
</template>
