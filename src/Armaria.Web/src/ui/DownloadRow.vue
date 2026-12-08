<script setup>
import ProgressBar from './ProgressBar.vue';

// A book still downloading or waiting (the Downloads page's list above its grid): the
// title, under it what's happening ("45% · 10 of 22 MB", "Waiting", "Download failed") and a bar
// (null: none, as for a failed one). #actions at the end: Retry, a ⋮ with Cancel. An item
// of a DownloadList.
defineProps({
  title: { type: String, required: true },
  detail: { type: String, default: null },
  progress: { type: Number, default: null },
});
</script>

<template>
  <li class="flex min-w-0 items-center gap-4 py-3">
    <div class="flex min-w-0 flex-1 flex-col gap-2">
      <div class="flex min-w-0 flex-col">
        <p class="ellipsis text-label">{{ title }}</p>
        <p v-if="detail" class="ellipsis text-secondary">{{ detail }}</p>
      </div>
      <ProgressBar v-if="progress !== null" :value="progress" label="Downloaded so far" />
    </div>
    <div v-if="$slots.actions" class="flex shrink-0 items-center gap-1">
      <slot name="actions" />
    </div>
  </li>
</template>
