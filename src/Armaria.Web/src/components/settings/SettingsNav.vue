<script setup>
import { useRouter } from 'vue-router';
import NavItem from '@/ui/NavItem.vue';
import { useSettingsTabs } from './settingsTabs.js';

// Settings' tabs as a list of links in their groups: beside the content on wide screens,
// and the whole of /settings on phones. A tab stays marked on its own pages (a user's page
// under Users).
defineProps({
  // The phone/tablet list: each row gets a chevron, since it opens a page of its own.
  drill: { type: Boolean, default: false },
});

const groups = useSettingsTabs();
const router = useRouter();
const path = (name) => router.resolve({ name }).path;
</script>

<template>
  <nav class="flex flex-col gap-6" aria-label="Settings">
    <div v-for="group in groups" :key="group.title ?? 'more'" class="flex flex-col gap-1">
      <p v-if="group.title" class="px-3 text-secondary">{{ group.title }}</p>
      <NavItem v-for="tab in group.tabs" :key="tab.name" :to="path(tab.name)" :match="path(tab.name)" :icon="tab.icon" :label="tab.label" :chevron="drill" />
    </div>
  </nav>
</template>
