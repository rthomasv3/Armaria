<script setup>
import { computed } from 'vue';
import { RouterLink, useRoute } from 'vue-router';
import Icon from './Icon.vue';

// One item in the phone's bottom bar: a destination (`to`, active like NavItem, `active`
// included) or
// an action (no `to`: emits `select`). Labels are 11px under an icon of the usual size
// (iOS's tab labels are 10pt, Material's 12sp), so the bar's four fit on the narrowest
// phones (20rem); one that still doesn't fit is cut short.
const props = defineProps({
  to: { type: [String, Object], default: null },
  icon: { type: [Object, Function], required: true },
  label: { type: String, required: true },
  match: { type: String, default: null },
  active: { type: Boolean, default: null },
});

const emit = defineEmits(['select']);

const route = useRoute();
const lit = computed(() => {
  if (!props.to) {
    return false;
  }
  if (props.active !== null) {
    return props.active;
  }
  return props.match ? route.path === props.match || route.path.startsWith(`${props.match}/`) : route.path === props.to;
});

const classes = computed(() => [
  'flex min-h-14 min-w-0 flex-col items-center justify-center gap-1 text-sm',
  // Not bold when active (as on iOS): the accent icon and brighter label show it, and a
  // bold label might not fit across at 20rem.
  lit.value ? 'text-on-surface' : 'text-on-frame-muted',
]);
</script>

<template>
  <RouterLink v-if="to" :to="to" :aria-current="lit ? (route.path === to ? 'page' : 'true') : undefined" :class="classes">
    <Icon :icon="icon" :class="lit ? 'text-accent' : ''" />
    <span class="ellipsis max-w-full text-[0.6875rem]">{{ label }}</span>
  </RouterLink>
  <button v-else type="button" :class="classes" @click="emit('select')">
    <Icon :icon="icon" />
    <span class="ellipsis max-w-full text-[0.6875rem]">{{ label }}</span>
  </button>
</template>
