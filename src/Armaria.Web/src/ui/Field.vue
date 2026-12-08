<script setup>
import { provideField } from './field.js';

// A label, the control (default slot), an optional hint and an error. The control
// picks up its id and descriptions from here. An error takes the hint's place, so the two
// never stack ("A password needs 8…" above "At least 8 characters").
const props = defineProps({
  label: { type: String, required: true },
  hint: { type: String, default: null },
  error: { type: String, default: null },
});

const field = provideField(props);
</script>

<template>
  <div class="flex flex-col gap-2">
    <label :for="field.id" class="text-label">{{ label }}</label>
    <slot />
    <p v-if="error" :id="field.errorId" class="text-secondary text-danger">{{ error }}</p>
    <p v-else-if="hint" :id="field.hintId" class="text-secondary">{{ hint }}</p>
  </div>
</template>
