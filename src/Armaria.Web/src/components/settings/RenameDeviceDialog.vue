<script setup>
import { computed, ref, watch } from 'vue';
import { renameDevice } from '@/api/devices.js';
import Button from '@/ui/Button.vue';
import Dialog from '@/ui/Dialog.vue';
import Field from '@/ui/Field.vue';
import TextInput from '@/ui/TextInput.vue';
import { focusFirstInvalid } from '@/ui/field.js';

// Rename a device ("Firefox on Android" to "Phone"). The name shows here and beside
// reading progress ("Last read yesterday on Phone"). `renamed` (device, new name).
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  // { id, name }
  device: { type: Object, required: true },
});

const emit = defineEmits(['renamed']);

const name = ref('');
const error = ref(null);
const dialogError = ref(null);
const busy = ref(false);

// Filled in on opening (also when it's mounted already open, as the Devices tab does).
watch(
  open,
  (value) => {
    if (value) {
      name.value = props.device.name;
      error.value = null;
      dialogError.value = null;
    }
  },
  { immediate: true },
);

const ready = computed(() => name.value.trim() !== '');

async function save() {
  error.value = null;
  dialogError.value = null;
  busy.value = true;
  try {
    await renameDevice(props.device.id, name.value);
    emit('renamed', props.device, name.value.trim());
    open.value = false;
  } catch (e) {
    if (e.code === 'invalid-device-name') {
      error.value = e.message;
      focusFirstInvalid();
    } else {
      dialogError.value = e.message;
    }
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <Dialog v-model:open="open" title="Rename device" :action-disabled="!ready" :busy="busy" :error="dialogError" @action="save">
    <form class="flex flex-col gap-6" @submit.prevent="save">
      <Field label="Name" :error="error" hint="Shown here and beside your reading progress.">
        <TextInput v-model="name" autocomplete="off" :maxlength="64" />
      </Field>
      <div class="hidden"><Button type="submit">Save</Button></div>
    </form>
  </Dialog>
</template>
