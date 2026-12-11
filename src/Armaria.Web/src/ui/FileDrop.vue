<script setup>
import { ref } from 'vue';
import IconUpload from '~icons/lucide/upload';
import IconTriangleAlert from '~icons/lucide/triangle-alert';
import { platform } from '@/platform/index.js';
import Icon from './Icon.vue';

// A place to drop one file, or tap to pick one (Upload): `label` and a `hint` under it
// (the formats and the size limit), `accept` for the picker. Emits `pick` with the File,
// or `several` when more than one was dropped at once (none is taken, so the page can say so).
// `busy` (a sentence) takes the place of the picker while something is checked first,
// and `problem` ({ title, message }) when the file can't go here at all; all three are
// one height, so the dialog around it doesn't jump.
const props = defineProps({
  label: { type: String, default: 'Drop a file here' },
  hint: { type: String, default: null },
  accept: { type: String, default: null },
  busy: { type: String, default: null },
  problem: { type: Object, default: null },
});

const emit = defineEmits(['pick', 'several']);

const over = ref(false);

async function choose() {
  const file = await platform.pickFile({ accept: props.accept ?? undefined });
  if (file) {
    emit('pick', file);
  }
}

function drop(event) {
  over.value = false;
  const files = event.dataTransfer?.files ?? [];
  if (files.length > 1) {
    emit('several');
  } else if (files.length === 1) {
    emit('pick', files[0]);
  }
}
</script>

<template>
  <div v-if="problem" class="flex min-h-44 flex-col items-center justify-center gap-1 rounded-card bg-control px-6 py-6 text-center" role="alert">
    <Icon :icon="IconTriangleAlert" class="text-heading text-warning-text" />
    <p class="pt-1 text-label">{{ problem.title }}</p>
    <p class="max-w-md text-secondary">{{ problem.message }}</p>
  </div>
  <div
    v-else-if="busy"
    class="flex min-h-44 items-center justify-center rounded-card border border-dashed border-popover-edge px-6 py-6 text-center"
    role="status"
  >
    <p class="animate-pulse text-body text-on-surface-muted">{{ busy }}</p>
  </div>
  <button
    v-else
    type="button"
    class="flex min-h-44 w-full flex-col items-center justify-center gap-1 rounded-card border border-dashed px-6 py-6 text-center transition-colors duration-fast ease-standard select-none"
    :class="over ? 'border-accent bg-nav-active' : 'border-popover-edge hover:bg-control'"
    @click="choose"
    @dragenter.prevent="over = true"
    @dragover.prevent="over = true"
    @dragleave.prevent="over = false"
    @drop.prevent="drop"
  >
    <Icon :icon="IconUpload" class="text-heading text-on-surface-muted" />
    <span class="pt-1 text-label">{{ label }}</span>
    <span class="text-body text-accent">or choose one</span>
    <span v-if="hint" class="pt-1 text-secondary">{{ hint }}</span>
  </button>
</template>
