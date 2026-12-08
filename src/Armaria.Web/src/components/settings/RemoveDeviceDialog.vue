<script setup>
import { ref, watch } from 'vue';
import { removeDevice } from '@/api/devices.js';
import Dialog from '@/ui/Dialog.vue';

// Remove a device: it's signed out and its reading settings forgotten; reading progress
// stays. For the device you're on it says you'll be signed out. The action is red.
// `removed` (device) once the server has done it.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  // { id, name, type, current, signedIn }
  device: { type: Object, required: true },
});

const emit = defineEmits(['removed']);

const busy = ref(false);
const error = ref(null);

watch(open, (value) => {
  if (value) {
    error.value = null;
  }
});

async function remove() {
  busy.value = true;
  error.value = null;
  try {
    await removeDevice(props.device.id);
    emit('removed', props.device);
    open.value = false;
  } catch (e) {
    error.value = e.message;
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <Dialog v-model:open="open" :title="`Remove ${device.name}?`" action="Remove device" danger :busy="busy" :error="error" @action="remove">
    <p v-if="device.current" class="text-body">
      This is the device you’re using: you’ll be signed out here, and its reading settings will be forgotten. Your reading progress
      stays.
    </p>
    <p v-else-if="device.type === 'ereader'" class="text-body">
      Its password stops working at once, so it can’t browse or sync any more. Your reading progress stays.
    </p>
    <p v-else class="text-body">
      {{ device.signedIn ? 'It will be signed out, and its' : 'Its' }} reading settings will be forgotten. Your reading progress stays.
      Signing in on it again adds it back.
    </p>
  </Dialog>
</template>
