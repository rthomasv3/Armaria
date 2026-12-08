<script setup>
import { computed } from 'vue';
import { RouterLink, useRoute } from 'vue-router';
import IconChevronRight from '~icons/lucide/chevron-right';
import Icon from './Icon.vue';
import Tooltip from './Tooltip.vue';

// One sidebar destination. Active when the route is `to` (or, with `match`, anything
// under that path), unless `active` says (the shell's sections follow the trail).
// Collapsed, it shows only the icon, with the label as a tooltip.
const props = defineProps({
  to: { type: [String, Object], required: true },
  icon: { type: [Object, Function], required: true },
  label: { type: String, required: true },
  match: { type: String, default: null },
  // Overrides the route matching when given.
  active: { type: Boolean, default: null },
  collapsed: { type: Boolean, default: false },
  // A trailing chevron: the row opens a page of its own (Settings' list on phones).
  chevron: { type: Boolean, default: false },
});

const route = useRoute();
const lit = computed(() => {
  if (props.active !== null) {
    return props.active;
  }
  return props.match ? route.path === props.match || route.path.startsWith(`${props.match}/`) : route.path === props.to;
});
</script>

<template>
  <Tooltip :text="label" side="right" :disabled="!collapsed">
    <RouterLink
      :to="to"
      :aria-current="lit ? (route.path === to ? 'page' : 'true') : undefined"
      :aria-label="collapsed ? label : undefined"
      class="group flex h-control-md items-center gap-3 rounded-control px-3 text-body whitespace-nowrap transition-colors duration-fast ease-standard"
      :class="[
        lit ? 'bg-nav-active font-semibold text-on-surface' : 'text-on-frame-muted hover:bg-control hover:text-on-surface',
        collapsed ? 'justify-center px-0' : '',
      ]"
    >
      <Icon :icon="icon" :class="lit ? 'text-accent' : ''" />
      <span v-if="!collapsed" class="ellipsis">{{ label }}</span>
      <Icon v-if="chevron && !collapsed" :icon="IconChevronRight" class="ml-auto text-on-frame-muted" />
    </RouterLink>
  </Tooltip>
</template>
