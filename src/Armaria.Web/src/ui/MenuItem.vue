<script setup>
import { computed } from 'vue';
import IconCheck from '~icons/lucide/check';
import Icon from './Icon.vue';
import { useMenuParts } from './menu.js';

// One action in a Menu or ContextMenu. `select` fires when it's picked. `filled`: the icon
// drawn solid, a toggle that's on (the reader's "Remove bookmark", like IconButton's).
// `checked` (true / false; null for a plain action): one of a set of choices, the picked
// one with a check at the end (the account menu's Light / Dark), read out as a radio item.
const props = defineProps({
  icon: { type: [Object, Function], default: null },
  danger: { type: Boolean, default: false },
  disabled: { type: Boolean, default: false },
  filled: { type: Boolean, default: false },
  checked: { type: Boolean, default: null },
});

const emit = defineEmits(['select']);

// Only on a choice: an attribute bound as undefined would drop the item's own menuitem role.
const radio = computed(() => (props.checked === null ? {} : { role: 'menuitemradio', 'aria-checked': String(props.checked) }));
const { Item } = useMenuParts();
</script>

<template>
  <component
    :is="Item"
    :disabled="disabled"
    v-bind="radio"
    class="flex h-control-md cursor-default pointer-fine:h-control-sm items-center gap-3 rounded-control px-3 text-body outline-none select-none data-disabled:opacity-40 data-highlighted:bg-control-hover"
    :class="danger ? 'text-danger' : ''"
    @select="emit('select', $event)"
  >
    <Icon v-if="icon" :icon="icon" :class="[danger ? '' : 'text-on-frame-muted', filled ? '*:fill-current' : '']" />
    <slot />
    <Icon v-if="props.checked" :icon="IconCheck" class="ml-auto text-accent" />
  </component>
</template>
