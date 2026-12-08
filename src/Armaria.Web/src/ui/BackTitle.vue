<script setup>
import IconArrowLeft from '~icons/lucide/arrow-left';
import IconButton from './IconButton.vue';

// The header's title on smaller screens: "← Discworld". The page's own name, cut off with
// an ellipsis, after a back arrow when there's somewhere to go back to (`backLabel` names
// it: "Back to Discworld"); the arrow emits `back`.
defineProps({
  title: { type: String, default: '' },
  backLabel: { type: String, default: null },
});
const emit = defineEmits(['back']);
</script>

<template>
  <div class="flex min-w-0 items-center gap-1">
    <IconButton v-if="backLabel" :icon="IconArrowLeft" :label="backLabel" class="shrink-0" @click="emit('back')" />
    <span class="min-w-0 ellipsis text-label text-on-surface">{{ title }}</span>
  </div>
</template>
