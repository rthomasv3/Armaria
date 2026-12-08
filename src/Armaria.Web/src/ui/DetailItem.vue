<script setup>
import { computed, useSlots } from 'vue';

// One row in a DetailList. The value is `value` or the default slot (for links);
// a row with neither is hidden, so pages can pass empty fields as they are.
const props = defineProps({
  label: { type: String, required: true },
  value: { type: [String, Number], default: null },
});

const slots = useSlots();
const shown = computed(() => Boolean(slots.default) || (props.value !== null && props.value !== ''));
</script>

<template>
  <template v-if="shown">
    <dt class="text-on-surface-muted">{{ label }}</dt>
    <dd class="min-w-0 break-words"><slot>{{ value }}</slot></dd>
  </template>
</template>
