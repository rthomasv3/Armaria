<script setup>
import { computed, ref, shallowRef, watch } from 'vue';
import { sizeText } from '@/offline/sizes.js';
import { useDownloadsStore } from '@/stores/downloads.js';
import Dialog from '@/ui/Dialog.vue';
import LoadingState from '@/ui/LoadingState.vue';

// A series' Download unread: every book in it that isn't finished
// (in-progress ones included), the ones already downloaded left out, asked first with the
// size ("Download 12 volumes? 1.8 GB"). Working the size out asks the server about each
// book (the file Read would open), so it says so while it does. A toast says when they've
// all arrived.
//   bookIds()   the unread books, in series order (may fetch them)
//   count(n)    "12 volumes", "1 book"
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  bookIds: { type: Function, required: true },
  count: { type: Function, required: true },
});

const downloads = useDownloadsStore();
const planned = shallowRef(null);
const error = ref(null);
const busy = ref(false);
let run = 0;

watch(open, async (value) => {
  if (!value) {
    return;
  }
  const mine = ++run;
  planned.value = null;
  error.value = null;
  try {
    const result = await downloads.planMany(await props.bookIds());
    if (mine === run) {
      planned.value = result;
    }
  } catch {
    if (mine === run) {
      error.value = 'Couldn’t work out what to download. Check your connection, then try again.';
    }
  }
});

const message = computed(() => {
  if (!planned.value) {
    return null;
  }
  const n = planned.value.plans.length;
  return n ? `Download ${props.count(n)}? ${sizeText(planned.value.bytes)}` : 'Everything unread here is already downloaded.';
});

async function download() {
  busy.value = true;
  error.value = null;
  try {
    const count = props.count;
    await downloads.downloadMany(planned.value.plans, { done: (n) => `Downloaded ${count(n)}` });
    open.value = false;
  } catch {
    error.value = 'Couldn’t start the downloads. Check your connection, then try again.';
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <Dialog
    v-model:open="open"
    title="Download unread"
    :action="planned?.plans.length ? 'Download' : null"
    :action-disabled="!planned"
    :busy="busy"
    :error="error"
    :cancel="planned && !planned.plans.length ? 'Close' : 'Cancel'"
    @action="download"
  >
    <div v-if="!planned && !error" class="flex flex-col gap-3" role="status">
      <p class="text-body text-on-surface-muted">Working out the size…</p>
      <LoadingState kind="lines" :count="1" />
    </div>
    <p v-else-if="message" class="text-body">{{ message }}</p>
  </Dialog>
</template>
