<script setup>
import { computed, inject } from 'vue';
import { useRouter } from 'vue-router';
import IconCircleAlert from '~icons/lucide/circle-alert';
import IconDownload from '~icons/lucide/download';
import IconRotateCcw from '~icons/lucide/rotate-ccw';
import IconServerOff from '~icons/lucide/server-off';
import IconWifiOff from '~icons/lucide/wifi-off';
import Button from './Button.vue';
import Icon from './Icon.vue';
import { online } from './online.js';

// Loading failed: what happened, and Try again (emits `retry`). With the `error`, a request
// that never reached the server (`error.unreachable`) says so instead of the title and
// message: "You're offline" when the browser has no connection, else "Can't reach the
// Armaria server". On a page (not inside a Dialog) it also offers Go to Downloads, once
// the Downloads page exists. An error that says the session has ended (a 401) draws
// nothing: the app is already on its way to the sign-in page, and the page's own message
// would only flash before it.
const props = defineProps({
  title: { type: String, default: 'Couldn’t load this' },
  message: { type: String, default: null },
  error: { type: Object, default: null },
  retrying: { type: Boolean, default: false },
});

const emit = defineEmits(['retry']);

const router = useRouter();
const inDialog = inject('inDialog', false);

const unreachable = computed(() => props.error?.unreachable === true);
const signedOut = computed(() => props.error?.status === 401);
const downloads = computed(() => unreachable.value && !inDialog && router.hasRoute('downloads'));
const shown = computed(() => {
  if (!unreachable.value) {
    return { icon: IconCircleAlert, title: props.title, message: props.message };
  }
  const message = downloads.value
    ? 'Your downloaded books are still here.'
    : online.value
      ? 'Check that the server is running, then try again.'
      : 'Check your connection, then try again.';
  return online.value
    ? { icon: IconServerOff, title: 'Can’t reach the Armaria server', message }
    : { icon: IconWifiOff, title: 'You’re offline', message };
});
</script>

<template>
  <div v-if="!signedOut" class="flex flex-col items-center gap-4 px-4 py-16 text-center" role="alert">
    <Icon :icon="shown.icon" class="size-10" :class="unreachable ? 'text-on-surface-muted' : 'text-danger'" />
    <div class="flex max-w-md flex-col gap-1.5">
      <p class="text-label">{{ shown.title }}</p>
      <p v-if="shown.message" class="text-body text-on-surface-muted">{{ shown.message }}</p>
    </div>
    <div class="flex flex-wrap justify-center gap-2">
      <Button v-if="downloads" variant="primary" :icon="IconDownload" :to="{ name: 'downloads' }">Go to Downloads</Button>
      <Button :icon="IconRotateCcw" :loading="retrying" @click="emit('retry')">Try again</Button>
    </div>
  </div>
</template>
