<script setup>
import { onMounted, ref } from 'vue';
import IconPlus from '~icons/lucide/plus';
import { listUsers } from '@/api/users.js';
import { dayText } from '@/components/books/reading.js';
import UserDialog from '@/components/settings/UserDialog.vue';
import { useLiveHints } from '@/composables/useLiveHints.js';
import { useSessionStore } from '@/stores/session.js';
import Button from '@/ui/Button.vue';
import ErrorState from '@/ui/ErrorState.vue';
import LoadingState from '@/ui/LoadingState.vue';
import RowLink from '@/ui/RowLink.vue';

// Settings -> Users (admins): everyone with an account, by
// name, each opening their own page; Add user. There's no users hint: another admin's
// changes show on the next visit (or after a reconnect).
const session = useSessionStore();
const users = ref(null);
const loading = ref(true);
const error = ref(null);
const adding = ref(false);

async function load() {
  error.value = null;
  try {
    users.value = await listUsers();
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

// "User · Last active today", "Admin · You". Last active is the newest of their devices'
// last use, which moves at most once a day: shown to the day, and not for yourself.
function detail(user) {
  const role = user.role === 'admin' ? 'Admin' : 'User';
  if (user.id === session.user?.id) {
    return `${role} · You`;
  }
  return `${role} · ${user.lastActiveAt ? `Last active ${dayText(user.lastActiveAt)}` : 'Never signed in'}`;
}
</script>

<template>
  <div class="flex flex-col gap-6">
    <div>
      <Button variant="primary" :icon="IconPlus" @click="adding = true">Add user</Button>
    </div>

    <LoadingState v-if="loading" kind="lines" :count="4" />
    <ErrorState v-else-if="error && !users" title="Couldn’t load the users" :error="error" :message="error.message" @retry="load" />
    <ul v-else class="flex flex-col">
      <li v-for="user in users" :key="user.id">
        <RowLink :to="{ name: 'settings-user', params: { userId: user.id } }" :title="user.username" :detail="detail(user)" />
      </li>
    </ul>

    <UserDialog v-model:open="adding" @saved="load" />
  </div>
</template>
