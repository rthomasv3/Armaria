<script setup>
import { onMounted, ref } from 'vue';
import IconEllipsisVertical from '~icons/lucide/ellipsis-vertical';
import IconKeyRound from '~icons/lucide/key-round';
import IconPencil from '~icons/lucide/pencil';
import IconPlus from '~icons/lucide/plus';
import IconTrash from '~icons/lucide/trash-2';
import { sessionEnded } from '@/api/client.js';
import { listDevices } from '@/api/devices.js';
import { dateText, dayText } from '@/components/books/reading.js';
import EReaderDialog from '@/components/settings/EReaderDialog.vue';
import RemoveDeviceDialog from '@/components/settings/RemoveDeviceDialog.vue';
import RenameDeviceDialog from '@/components/settings/RenameDeviceDialog.vue';
import { useLiveHints } from '@/composables/useLiveHints.js';
import { useSessionStore } from '@/stores/session.js';
import Button from '@/ui/Button.vue';
import ErrorState from '@/ui/ErrorState.vue';
import IconButton from '@/ui/IconButton.vue';
import LoadingState from '@/ui/LoadingState.vue';
import Menu from '@/ui/Menu.vue';
import MenuItem from '@/ui/MenuItem.vue';

// Settings -> Devices: every app you've signed in on,
// this one first, and your e-readers: Rename, and Remove (signs it out and forgets its
// reading settings; an e-reader's password stops working). One that signed itself out stays
// listed as Signed out until it's removed or signs in again. Add e-reader at the top makes a
// device password for an e-reader (OPDS, KOReader sync); an e-reader's New password replaces
// a lost one.
const session = useSessionStore();
const devices = ref(null);
const loading = ref(true);
const error = ref(null);
const renaming = ref(null);
const removing = ref(null);
// The e-reader dialog: { device } for New password, { device: null } to add one.
const ereader = ref(null);

async function load() {
  error.value = null;
  try {
    devices.value = await listDevices();
  } catch (e) {
    error.value = e;
  } finally {
    loading.value = false;
  }
}

onMounted(load);
useLiveHints((hint) => {
  if (hint.type === 'reconnected') {
    load();
  }
});

// "This device", "Signed out · Last used November 28", "Last used yesterday". Last use moves
// at most once a day, so it's shown to the day (and not for this device, in use now).
function detail(device) {
  if (device.current) {
    return 'This device';
  }
  const used = device.lastUsedAt ? `Last used ${dayText(device.lastUsedAt)}` : `Added ${dateText(device.createdAt)}`;
  if (device.type === 'ereader') {
    return `E-reader · ${used}`;
  }
  return device.signedIn ? used : `Signed out · ${used}`;
}

// A new e-reader joins the list; a new password changes nothing it shows.
function ereaderSaved() {
  load();
}

function renamed(device, name) {
  device.name = name;
  if (device.current) {
    session.refresh();
  }
}

// This device: the server has signed it out, so sign out here as a 401 would.
function removed(device) {
  if (device.current) {
    sessionEnded();
  } else {
    devices.value = devices.value.filter((d) => d.id !== device.id);
  }
}
</script>

<template>
  <div class="flex flex-col gap-6">
    <div>
      <Button :icon="IconPlus" @click="ereader = { device: null }">Add e-reader</Button>
    </div>
    <LoadingState v-if="loading" kind="lines" :count="4" />
    <ErrorState v-else-if="error && !devices" title="Couldn’t load your devices" :error="error" :message="error.message" @retry="load" />
    <ul v-else class="flex flex-col divide-y divide-seam">
      <li v-for="device in devices" :key="device.id" class="flex items-center gap-4 py-4 first:pt-0">
        <div class="flex min-w-0 flex-1 flex-col gap-1">
          <p class="ellipsis text-label">{{ device.name }}</p>
          <p class="text-secondary">{{ detail(device) }}</p>
        </div>
        <Menu>
          <template #trigger>
            <IconButton :icon="IconEllipsisVertical" :label="`More for ${device.name}`" variant="secondary" />
          </template>
          <MenuItem :icon="IconPencil" @select="renaming = device">Rename</MenuItem>
          <MenuItem v-if="device.type === 'ereader'" :icon="IconKeyRound" @select="ereader = { device }">New password</MenuItem>
          <MenuItem :icon="IconTrash" danger @select="removing = device">Remove</MenuItem>
        </Menu>
      </li>
    </ul>

    <RenameDeviceDialog
      v-if="renaming"
      :open="renaming !== null"
      :device="renaming"
      @update:open="(open) => !open && (renaming = null)"
      @renamed="renamed"
    />
    <EReaderDialog
      v-if="ereader"
      :open="ereader !== null"
      :device="ereader.device"
      @update:open="(open) => !open && (ereader = null)"
      @saved="ereaderSaved"
    />
    <RemoveDeviceDialog
      v-if="removing"
      :open="removing !== null"
      :device="removing"
      @update:open="(open) => !open && (removing = null)"
      @removed="removed"
    />
  </div>
</template>
