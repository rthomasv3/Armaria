<script setup>
import { RouterLink } from 'vue-router';
import IconChevronRight from '~icons/lucide/chevron-right';
import Icon from './Icon.vue';

// A row in a list that opens a page of its own (a user in Settings -> Users): the title, a
// line of detail under it and a chevron. The whole row is the link, lit on hover.
defineProps({
  to: { type: [String, Object], required: true },
  title: { type: String, required: true },
  detail: { type: String, default: null },
});
</script>

<template>
  <RouterLink
    :to="to"
    class="flex items-center gap-4 rounded-control px-3 py-3 transition-colors duration-fast ease-standard hover:bg-control"
  >
    <span class="flex min-w-0 flex-1 flex-col gap-1">
      <span class="ellipsis text-label">{{ title }}</span>
      <span v-if="detail" class="text-secondary">{{ detail }}</span>
    </span>
    <Icon :icon="IconChevronRight" class="text-on-surface-muted" />
  </RouterLink>
</template>
