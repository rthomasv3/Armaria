<script setup>
import { ref } from 'vue';
import ChangePasswordDialog from '@/components/settings/ChangePasswordDialog.vue';
import { useSessionStore } from '@/stores/session.js';
import Button from '@/ui/Button.vue';
import DetailItem from '@/ui/DetailItem.vue';
import DetailList from '@/ui/DetailList.vue';

// Settings -> Account: who you are, and changing your password. Signing out from here
// clears the user a moment before the page goes, so it's read with `?.`.
const session = useSessionStore();
const changing = ref(false);
</script>

<template>
  <div class="flex flex-col gap-6">
    <DetailList>
      <DetailItem label="Username" :value="session.user?.username" />
      <DetailItem label="Role" :value="session.isAdmin ? 'Admin' : 'User'" />
    </DetailList>
    <div>
      <Button @click="changing = true">Change password</Button>
    </div>
    <ChangePasswordDialog v-model:open="changing" :username="session.user?.username ?? ''" />
  </div>
</template>
