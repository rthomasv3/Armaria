<script setup>
import { useId } from 'vue';
import { SwitchRoot, SwitchThumb } from 'reka-ui';

// An on/off setting with its label beside it (and an optional hint under the label).
// The header's theme switch is its own component (ThemeSwitch).
const model = defineModel({ type: Boolean, default: false });

defineProps({
  label: { type: String, required: true },
  hint: { type: String, default: null },
  disabled: { type: Boolean, default: false },
});

const id = useId();
</script>

<template>
  <div class="flex items-center justify-between gap-4">
    <div class="flex min-w-0 flex-col gap-0.5">
      <label :for="id" class="text-body">{{ label }}</label>
      <p v-if="hint" :id="`${id}-hint`" class="text-secondary">{{ hint }}</p>
    </div>
    <SwitchRoot
      :id="id"
      v-model="model"
      :disabled="disabled"
      :aria-describedby="hint ? `${id}-hint` : undefined"
      class="relative h-7 w-12 shrink-0 rounded-full bg-switch-track transition-colors duration-fast ease-standard before:absolute before:inset-x-0 before:-inset-y-2 disabled:opacity-40 data-[state=checked]:bg-button"
    >
      <SwitchThumb
        class="absolute top-0.5 left-0.5 size-6 rounded-full bg-knob shadow-sm transition-transform duration-base ease-standard data-[state=checked]:translate-x-5 data-[state=checked]:bg-on-button"
      />
    </SwitchRoot>
  </div>
</template>
