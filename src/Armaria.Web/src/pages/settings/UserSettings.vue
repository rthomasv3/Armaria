<script setup>
import { computed, inject, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import IconUserRound from '~icons/lucide/user-round';
import { getUser } from '@/api/users.js';
import { dateText, dayText } from '@/components/books/reading.js';
import DeleteUserDialog from '@/components/settings/DeleteUserDialog.vue';
import ResetPasswordDialog from '@/components/settings/ResetPasswordDialog.vue';
import UserDialog from '@/components/settings/UserDialog.vue';
import { useLiveHints } from '@/composables/useLiveHints.js';
import { usePageTitle } from '@/composables/usePageTitle.js';
import { useResource } from '@/composables/useResource.js';
import { useLibrariesStore } from '@/stores/libraries.js';
import { useSessionStore } from '@/stores/session.js';
import Button from '@/ui/Button.vue';
import DetailItem from '@/ui/DetailItem.vue';
import DetailList from '@/ui/DetailList.vue';
import EmptyState from '@/ui/EmptyState.vue';
import ErrorState from '@/ui/ErrorState.vue';
import LoadingState from '@/ui/LoadingState.vue';
import TextLink from '@/ui/TextLink.vue';

// Settings -> Users -> one user (admins): role, whether they may upload, which libraries
// they see, when they joined and were last active; Edit (name, role, the upload switch and
// the libraries), Reset password and Delete. On your own
// page the role is fixed, and there's no reset (Account changes your password) or delete:
// another admin does those, so there's always an admin.
const route = useRoute();
const router = useRouter();
const session = useSessionStore();
const { data: user, loading, notFound, error, reload, refresh } = useResource(() => route.params.userId, getUser);
const self = computed(() => user.value?.id === session.user?.id);
// "Today", "Yesterday", "November 28": a device's last use moves at most once a day.
const lastActive = computed(() => {
  const at = user.value?.lastActiveAt;
  const text = at ? dayText(at) : 'never signed in';
  return text[0].toUpperCase() + text.slice(1);
});
// "All" (an admin, or the All libraries switch), the names of the ones they were given, or
// "None". Nothing until the libraries are known.
const libraries = useLibrariesStore();
libraries.ensureLoaded().catch(() => {});
const librariesText = computed(() => {
  if (!user.value) {
    return null;
  }
  if (user.value.role === 'admin' || user.value.allLibraries) {
    return 'All';
  }
  if (!libraries.loaded) {
    return null;
  }
  const given = new Set(user.value.libraryIds);
  return libraries.libraries.filter((library) => given.has(library.id)).map((library) => library.name).join(', ') || 'None';
});
const editing = ref(false);
const resetting = ref(false);
const deleting = ref(false);

const title = inject('settingsTitle');
watch(
  () => user.value?.username,
  (name) => {
    title.value = name ?? null;
  },
  { immediate: true },
);
usePageTitle(() => user.value?.username);

// A library removed takes its switch with it, and one renamed changes the line.
useLiveHints((hint) => {
  if (hint.type === 'reconnected' || hint.type === 'libraries') {
    refresh();
  }
});

// Saved: this page shows the change; the list is fetched again when it's next shown. Your
// own name also changes in the header (the session).
function saved(changed) {
  user.value = changed;
  if (self.value) {
    session.refresh();
  }
}

function deleted() {
  router.replace({ name: 'settings-users' });
}
</script>

<template>
  <LoadingState v-if="loading" kind="lines" :count="3" />
  <EmptyState v-else-if="notFound" :icon="IconUserRound" title="No such user" message="They may have been deleted.">
    <template #action><TextLink :to="{ name: 'settings-users' }">All users</TextLink></template>
  </EmptyState>
  <ErrorState v-else-if="error" title="Couldn’t load this user" :error="error" :message="error.message" @retry="reload" />
  <div v-else class="flex flex-col gap-6">
    <DetailList>
      <DetailItem label="Role" :value="user.role === 'admin' ? 'Admin' : 'User'" />
      <DetailItem label="Uploading" :value="user.role === 'admin' || user.canUpload ? 'Allowed' : 'Not allowed'" />
      <DetailItem label="Libraries" :value="librariesText" />
      <DetailItem label="Added" :value="dateText(user.createdAt)" />
      <DetailItem v-if="!self" label="Last active" :value="lastActive" />
    </DetailList>
    <p v-if="self" class="text-body text-on-surface-muted">
      This is you. Change your password in <TextLink :to="{ name: 'settings-account' }">Account</TextLink>.
    </p>
    <div class="flex flex-wrap gap-3">
      <Button @click="editing = true">Edit</Button>
      <template v-if="!self">
        <Button @click="resetting = true">Reset password</Button>
        <Button variant="danger" @click="deleting = true">Delete user</Button>
      </template>
    </div>

    <UserDialog v-model:open="editing" :user="user" :self="self" @saved="saved" />
    <ResetPasswordDialog v-if="!self" v-model:open="resetting" :user="user" />
    <DeleteUserDialog v-if="!self" v-model:open="deleting" :user="user" @deleted="deleted" />
  </div>
</template>
