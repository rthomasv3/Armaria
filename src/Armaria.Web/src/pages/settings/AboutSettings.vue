<script setup>
import { computed, onMounted, ref, shallowRef } from 'vue';
import { getAbout, getUpdate } from '@/api/about.js';
import NoticesDialog from '@/components/settings/NoticesDialog.vue';
import { useSessionStore } from '@/stores/session.js';
import Button from '@/ui/Button.vue';
import TextButton from '@/ui/TextButton.vue';
import TextLink from '@/ui/TextLink.vue';

// Settings -> About: the app, the version the server is running (src/Directory.Build.props,
// with the commit for anything but a release build) and its license, and the third-party
// notices (NoticesDialog). This device's copy of the app is kept by the service worker
// (src/sw.js) and moves to a new version on its own once every copy of the app is closed,
// so About only speaks up when the copy here isn't the build the server is serving: older,
// newer, or just another build (Cloudflare once handed out a cached sw.js that put phones
// back on the previous deploy). Then it checks for the server's version and offers "Update
// now", which switches at once and loads the page again. The switch can take a while:
// Chromium only lets the new version take over once the old one has been idle (up to about
// 30 s), so it waits as long as it takes.
//
// Admins are also told when a release newer than the server's is out ("Armaria 1.2.0 is
// available", with its release notes on GitHub): the server checks once a day, and this
// asks it what it found.
const session = useSessionStore();
// { version, url } once the server says a newer release is out; null otherwise.
const newRelease = ref(null);
const deviceVersion = import.meta.env.APP_VERSION;
// Null until the server answers, and for good if it can't be reached (offline). The header
// shows this device's version until then, which is the server's too in the usual case, so
// nothing changes when the answer arrives; when it isn't, the header changes as the lines
// about the two versions appear under it.
const serverVersion = ref(null);
const noticesOpen = ref(false);

const differs = computed(() => serverVersion.value !== null && serverVersion.value !== deviceVersion);

// The service worker's side, checked once this device turns out to differ. `registration`
// is null without one (development, a private window): a reload then gets the server's
// build straight away.
const registration = shallowRef(null);
const checking = ref(false);
const checkFailed = ref(false);
const installing = ref(false);
const waiting = ref(false);
const updating = ref(false);

function readState() {
  installing.value = Boolean(registration.value?.installing);
  waiting.value = Boolean(registration.value?.waiting);
}

async function checkForUpdate() {
  if (!registration.value) {
    registration.value = (await navigator.serviceWorker?.getRegistration('/')) ?? null;
    if (!registration.value) {
      return;
    }
    const follow = () => registration.value.installing?.addEventListener('statechange', readState);
    registration.value.addEventListener('updatefound', () => {
      readState();
      follow();
    });
    follow();
  }
  checking.value = true;
  checkFailed.value = false;
  try {
    await registration.value.update();
  } catch {
    checkFailed.value = true;
  } finally {
    checking.value = false;
    readState();
  }
}

// The waiting version takes over, then the page loads again from it. Without a service
// worker, a reload is all it takes.
function updateNow() {
  if (updating.value) {
    return;
  }
  const next = registration.value?.waiting;
  if (!registration.value) {
    updating.value = true;
    location.reload();
    return;
  }
  if (!next) {
    return;
  }
  updating.value = true;
  navigator.serviceWorker.addEventListener('controllerchange', () => location.reload(), { once: true });
  next.postMessage('skipWaiting');
}

onMounted(async () => {
  try {
    serverVersion.value = (await getAbout()).version;
  } catch {
    // Offline or the server is down: this device's version stays.
  }
  if (differs.value) {
    checkForUpdate().catch(() => {});
  }
  if (session.isAdmin) {
    try {
      newRelease.value = (await getUpdate()).available;
    } catch {
      // Not worth a message: About stays as it is.
    }
  }
});
</script>

<template>
  <div class="flex flex-col gap-10">
    <div class="flex flex-col gap-4">
      <div class="flex items-center gap-4">
        <img src="/icon.svg" alt="" class="size-14 shrink-0" />
        <div class="flex min-w-0 flex-col">
          <span class="text-label">Armaria</span>
          <span class="text-secondary">Version {{ serverVersion ?? deviceVersion }} · MIT License</span>
        </div>
      </div>
      <p v-if="newRelease" class="text-body">
        Armaria {{ newRelease.version }} is available.
        <TextLink :href="newRelease.url">Release notes</TextLink>
      </p>
      <p class="text-body">
        Free and open source. View the
        <TextButton @click="noticesOpen = true">third-party notices</TextButton>
        for bundled software.
      </p>
    </div>
    <div v-if="differs" class="flex flex-col items-start gap-3">
      <p class="text-body">This device is using version {{ deviceVersion }} of the app. The server has {{ serverVersion }}.</p>
      <Button v-if="!registration || waiting" size="sm" :loading="updating" @click="updateNow">{{ updating ? 'Updating…' : 'Update now' }}</Button>
      <p v-else-if="checking || installing" class="text-secondary">Getting the new version…</p>
      <template v-else>
        <p class="text-secondary">{{ checkFailed ? 'Couldn’t reach the server to get it.' : 'Couldn’t get the new version yet.' }}</p>
        <Button size="sm" @click="checkForUpdate">Try again</Button>
      </template>
    </div>
    <NoticesDialog v-model:open="noticesOpen" />
  </div>
</template>
