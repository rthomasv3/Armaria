<script setup>
import { computed, onBeforeUnmount, ref } from 'vue';
import { useRouter } from 'vue-router';
import IconLogOut from '~icons/lucide/log-out';
import IconMonitorSmartphone from '~icons/lucide/monitor-smartphone';
import IconMoon from '~icons/lucide/moon';
import IconSun from '~icons/lucide/sun';
import IconUserRound from '~icons/lucide/user-round';
import { useDownloadsStore } from '@/stores/downloads.js';
import { useLibrariesStore } from '@/stores/libraries.js';
import { useProgressQueueStore } from '@/stores/progressQueue.js';
import { sizeText } from '@/offline/sizes.js';
import { useSessionStore } from '@/stores/session.js';
import { useThemeStore } from '@/stores/theme.js';
import AvatarButton from '@/ui/AvatarButton.vue';
import Dialog from '@/ui/Dialog.vue';
import Menu from '@/ui/Menu.vue';
import MenuItem from '@/ui/MenuItem.vue';
import MenuLabel from '@/ui/MenuLabel.vue';
import MenuSeparator from '@/ui/MenuSeparator.vue';
import { online } from '@/ui/online.js';
import { toast } from '@/ui/toast.js';

// The header's account menu: who's signed in, Account and Devices (their Settings tabs),
// on phones Light / Dark (the header's theme switch is only on wider screens), and Sign
// out set apart below. Signing out needs the server (the session cookie can't be
// cleared from here), so it's held back while there's no connection, and a sign-out that
// doesn't reach the server leaves this device signed in, saying so in a toast. Reading
// changes made offline and still waiting (stores/progressQueue.js) are sent first; if they
// can't be, it doesn't sign out, so nothing read here is lost.
const router = useRouter();
const session = useSessionStore();
const libraries = useLibrariesStore();
const downloads = useDownloadsStore();
const queue = useProgressQueueStore();
const theme = useThemeStore();

// Under 48rem the header has no theme switch, so the theme is picked here.
const phoneQuery = matchMedia('(width < 48rem)');
const phone = ref(phoneQuery.matches);
const onPhoneChange = (e) => (phone.value = e.matches);
phoneQuery.addEventListener('change', onPhoneChange);
onBeforeUnmount(() => phoneQuery.removeEventListener('change', onPhoneChange));

// A deliberate sign-out also removes this user's downloads from the device, so with any
// it asks first, saying how many and how much.
const asking = ref(false);
const busy = ref(false);
const error = ref(null);
const kept = computed(() => downloads.list.filter((r) => r.state === 'done'));
const question = computed(() => {
  const n = kept.value.length;
  if (!n) {
    return 'Sign out and cancel the downloads in progress on this device?';
  }
  const bytes = kept.value.reduce((sum, r) => sum + (r.size ?? 0), 0);
  const books = n === 1 ? 'your downloaded book' : `your ${n.toLocaleString()} downloaded books`;
  return `Sign out and remove ${books} (${sizeText(bytes)}) from this device?`;
});

function chooseSignOut() {
  if (downloads.list.length) {
    error.value = null;
    asking.value = true;
  } else {
    signOut();
  }
}

async function signOut() {
  const userId = session.user.id;
  busy.value = true;
  try {
    if (!(await queue.flushForSignOut())) {
      throw new Error('Reading changes are still waiting to be sent');
    }
    await session.signOut();
  } catch {
    if (asking.value) {
      error.value = 'Couldn’t sign out. Check your connection, then try again.';
    } else {
      toast('Couldn’t sign out. Check your connection.');
    }
    return;
  } finally {
    busy.value = false;
  }
  asking.value = false;
  await downloads.removeAll(userId).catch(() => {});
  await queue.removeAll(userId);
  libraries.clear();
  await router.replace({ name: 'sign-in' });
}
</script>

<template>
  <Menu v-if="session.user">
    <template #trigger>
      <AvatarButton :name="session.user.username" label="Account" />
    </template>
    <MenuLabel>Signed in as {{ session.user.username }}</MenuLabel>
    <MenuSeparator />
    <MenuItem :icon="IconUserRound" @select="router.push({ name: 'settings-account' })">Account</MenuItem>
    <MenuItem :icon="IconMonitorSmartphone" @select="router.push({ name: 'settings-devices' })">Devices</MenuItem>
    <template v-if="phone">
      <MenuSeparator />
      <MenuItem :icon="IconSun" :checked="!theme.isDark" @select="theme.setDark(false)">Light</MenuItem>
      <MenuItem :icon="IconMoon" :checked="theme.isDark" @select="theme.setDark(true)">Dark</MenuItem>
    </template>
    <MenuSeparator />
    <MenuItem :icon="IconLogOut" :disabled="!online" @select="chooseSignOut">Sign out</MenuItem>
    <MenuLabel v-if="!online">Signing out needs a connection</MenuLabel>
  </Menu>
  <Dialog v-model:open="asking" title="Sign out" action="Sign out" danger :busy="busy" :error="error" @action="signOut">
    <p class="text-body">{{ question }}</p>
  </Dialog>
</template>
