<script setup>
import { computed, ref, watch } from 'vue';
import { addEReader, newDevicePassword } from '@/api/devices.js';
import { useSessionStore } from '@/stores/session.js';
import Button from '@/ui/Button.vue';
import CopyField from '@/ui/CopyField.vue';
import Dialog from '@/ui/Dialog.vue';
import Field from '@/ui/Field.vue';
import TextInput from '@/ui/TextInput.vue';
import { focusFirstInvalid } from '@/ui/field.js';

// An e-reader's device password, in two steps:
//   Add e-reader (no `device`): a name ("Kobo"), then what to type into the e-reader
//   New password (`device`): "the current one stops working", then the same
// The second step shows the username, the password (four words, large) and the OPDS and
// KOReader sync addresses, each with Copy. The password is never shown again (the server
// keeps only a hash). `saved` (device) once the server has made it.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  // { id, name } for New password.
  device: { type: Object, default: null },
});

const emit = defineEmits(['saved']);

const session = useSessionStore();
const name = ref('');
const nameError = ref(null);
const error = ref(null);
const busy = ref(false);
// { device, password } once made.
const made = ref(null);

watch(
  open,
  (value) => {
    if (value) {
      name.value = '';
      nameError.value = null;
      error.value = null;
      made.value = null;
    }
  },
  { immediate: true },
);

// The address this browser reaches the server at, so it's right behind a reverse proxy.
const origin = window.location.origin;
const title = computed(() => {
  if (made.value) {
    return props.device ? `New password for ${made.value.device.name}` : `${made.value.device.name} is ready`;
  }
  return props.device ? `New password for ${props.device.name}?` : 'Add e-reader';
});
const action = computed(() => {
  if (made.value) {
    return null;
  }
  return props.device ? 'New password' : 'Add';
});

async function run() {
  nameError.value = null;
  error.value = null;
  busy.value = true;
  try {
    made.value = props.device ? await newDevicePassword(props.device.id) : await addEReader(name.value);
    emit('saved', made.value.device);
  } catch (e) {
    if (e.code === 'invalid-device-name') {
      nameError.value = e.message;
      focusFirstInvalid();
    } else {
      error.value = e.message;
    }
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <Dialog
    v-model:open="open"
    :title="title"
    :action="action"
    :action-disabled="!device && !made && !name.trim()"
    :busy="busy"
    :error="error"
    @action="run"
  >
    <div v-if="made" class="flex flex-col gap-5">
      <p class="text-body">Type these into the e-reader’s OPDS catalog or KOReader’s progress sync.</p>
      <CopyField label="Username" :value="session.user?.username ?? ''" />
      <div class="flex flex-col gap-2">
        <CopyField label="Password" :value="made.password" large />
        <p class="text-secondary">This password is shown only once.</p>
      </div>
      <CopyField label="OPDS catalog" :value="`${origin}/opds`" />
      <CopyField label="KOReader sync server" :value="`${origin}/kosync`" />
    </div>
    <p v-else-if="device" class="text-body">
      Its current password stops working at once, and you’ll type the new one into the e-reader. Its reading history stays.
    </p>
    <form v-else class="flex flex-col gap-6" @submit.prevent="run">
      <Field label="Name" :error="nameError" hint="Shown in your devices and beside your reading progress.">
        <TextInput v-model="name" autocomplete="off" :maxlength="64" placeholder="Kobo" />
      </Field>
      <div class="hidden"><Button type="submit">Add</Button></div>
    </form>
  </Dialog>
</template>
