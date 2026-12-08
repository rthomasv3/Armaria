<script setup>
import { computed } from 'vue';
import { RouterLink } from 'vue-router';
import IconLoader from '~icons/lucide/loader-circle';
import { buttonVariants, controlHeight, controlPadding, isButtonVariant, isSize } from './controls.js';
import Icon from './Icon.vue';

// A text button. With `to` it's a router link that looks like a button (`replace`: it
// replaces this history entry, as stepping through a series' volumes does); with `href`
// a plain link (`download` saves the file instead of opening it).
// `loading` shows a spinner (the only place spinners appear) and blocks clicks.
const props = defineProps({
  variant: { type: String, default: 'secondary', validator: isButtonVariant },
  size: { type: String, default: 'md', validator: isSize },
  icon: { type: [Object, Function], default: null },
  to: { type: [String, Object], default: null },
  replace: { type: Boolean, default: false },
  href: { type: String, default: null },
  download: { type: [Boolean, String], default: false },
  type: { type: String, default: 'button' },
  disabled: { type: Boolean, default: false },
  loading: { type: Boolean, default: false },
});

const classes = computed(() => [
  'inline-flex shrink-0 items-center justify-center gap-2 rounded-control whitespace-nowrap text-body',
  'transition-colors duration-fast ease-standard',
  'disabled:cursor-default disabled:opacity-40 aria-disabled:pointer-events-none aria-disabled:opacity-40',
  controlHeight[props.size],
  controlPadding[props.size],
  buttonVariants[props.variant],
]);
</script>

<template>
  <RouterLink v-if="to" :to="to" :replace="replace" :class="classes" :aria-disabled="disabled || undefined">
    <Icon v-if="icon" :icon="icon" />
    <slot />
  </RouterLink>
  <a v-else-if="href" :href="href" :download="download === true ? '' : download || undefined" :class="classes">
    <Icon v-if="icon" :icon="icon" />
    <slot />
  </a>
  <button v-else :type="type" :class="classes" :disabled="disabled || loading" :aria-busy="loading || undefined">
    <Icon v-if="loading" :icon="IconLoader" class="animate-spin" />
    <Icon v-else-if="icon" :icon="icon" />
    <slot />
  </button>
</template>
