<script setup>
import { ref, watch } from 'vue';
import { getNotices } from '@/api/about.js';
import Dialog from '@/ui/Dialog.vue';
import ErrorState from '@/ui/ErrorState.vue';
import LoadingState from '@/ui/LoadingState.vue';

// Settings -> About's third-party notices: THIRD-PARTY-NOTICES.txt as the server shipped
// it, shown as written (its columns need the monospace text-log); a line too long for the
// dialog wraps, as in Settings -> Logs. Fetched on the first opening and kept.
const open = defineModel('open', { type: Boolean, default: false });

const text = ref(null);
const error = ref(null);
const loading = ref(false);

async function load() {
  loading.value = true;
  error.value = null;
  try {
    text.value = await getNotices();
  } catch (e) {
    error.value = e;
  } finally {
    loading.value = false;
  }
}

watch(open, (value) => {
  if (value && text.value === null && !loading.value) {
    load();
  }
});
</script>

<template>
  <Dialog v-model:open="open" title="Third-party notices" :action="null" wide>
    <pre v-if="text !== null" class="text-log break-words whitespace-pre-wrap">{{ text }}</pre>
    <ErrorState v-else-if="error" title="Couldn’t load the notices" :error="error" :message="error.message" :retrying="loading" @retry="load" />
    <LoadingState v-else kind="lines" />
  </Dialog>
</template>
