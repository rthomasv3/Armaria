<script setup>
import { computed, nextTick, onBeforeUnmount, onMounted, ref, useSlots, watch } from 'vue';
import IconEllipsisVertical from '~icons/lucide/ellipsis-vertical';
import Button from './Button.vue';
import IconButton from './IconButton.vue';
import Menu from './Menu.vue';
import MenuItem from './MenuItem.vue';
import MenuSeparator from './MenuSeparator.vue';
import Tooltip from './Tooltip.vue';

// A page's actions on one line (the book page, a series): the `primary` button, then the
// `actions` in priority order as long as they fit, and a ⋮ holding the ones that don't
// (first, in the same order) above the #menu slot's own items. It measures again when its
// width or the actions change. When every action has gone into the ⋮ (phones), the primary
// fills the line beside it.
//   primary   { label, icon, to | select, loading }; never moves into the ⋮
//   actions   [{ key, label, menuLabel (in the ⋮, if different), icon, tip (tooltip),
//               to | select, loading, disabled, danger }]
//   #fixed    controls that never move into the ⋮ (a series' selects): after the primary
//             from 48rem, on their own full-width line under the bar below that
//   #menu     MenuItems always in the ⋮
const props = defineProps({
  primary: { type: Object, default: null },
  actions: { type: Array, default: () => [] },
  menuLabel: { type: String, default: 'More' },
});

const slots = useSlots();
const root = ref(null);
const measurer = ref(null);
const fixedEl = ref(null);
const shown = ref(props.actions.length);
const wide = ref(true);

const visible = computed(() => props.actions.slice(0, shown.value));
const overflow = computed(() => props.actions.slice(shown.value));
const hasMenu = computed(() => overflow.value.length > 0 || Boolean(slots.menu));
const fixedOnLine = computed(() => Boolean(slots.fixed) && wide.value);
const grow = computed(() => shown.value === 0 && !fixedOnLine.value);

function measure() {
  const box = root.value;
  const copies = measurer.value?.children;
  if (!box || !copies) {
    return;
  }
  const gap = parseFloat(getComputedStyle(box).columnGap) || 0;
  // Fractional widths, and a pixel to spare: rounded ones that "just fit" wrapped.
  const width = box.getBoundingClientRect().width - 1;
  const size = (el) => el.getBoundingClientRect().width;
  // The copies: the primary (if any), the ⋮, then each action at its own width.
  const offset = props.primary ? 1 : 0;
  const primary = props.primary ? size(copies[0]) : 0;
  const more = size(copies[offset]);
  const widths = [...copies].slice(offset + 1).map(size);
  let used = primary + (fixedOnLine.value && fixedEl.value ? (primary ? gap : 0) + size(fixedEl.value) : 0);
  let count = 0;
  for (let i = 0; i < widths.length; i++) {
    const needMore = Boolean(slots.menu) || i < widths.length - 1;
    const next = used + (used ? gap : 0) + widths[i];
    if (next + (needMore ? gap + more : 0) > width) {
      break;
    }
    used = next;
    count++;
  }
  shown.value = count;
}

let observer = null;
const query = typeof window === 'undefined' ? null : window.matchMedia('(min-width: 48rem)');
function onQuery() {
  wide.value = query.matches;
  nextTick(measure);
}

onMounted(() => {
  wide.value = query?.matches ?? true;
  observer = new ResizeObserver(() => measure());
  observer.observe(root.value);
  query?.addEventListener('change', onQuery);
  measure();
  document.fonts?.ready.then(measure);
});
onBeforeUnmount(() => {
  observer?.disconnect();
  query?.removeEventListener('change', onQuery);
});
watch(
  () => [props.primary?.label, props.actions.map((a) => a.label).join('\n')],
  () => nextTick(measure),
);

function run(action) {
  action.select?.();
}
</script>

<template>
  <div ref="root" class="relative flex flex-wrap items-center gap-2">
    <!-- Every button at its natural width, out of sight, to measure what fits. -->
    <div class="pointer-events-none invisible absolute top-0 left-0 h-0 w-0 overflow-hidden" aria-hidden="true">
      <div ref="measurer" class="flex w-max gap-2">
        <Button v-if="primary" variant="primary" :icon="primary.icon" tabindex="-1">{{ primary.label }}</Button>
        <IconButton :icon="IconEllipsisVertical" :label="menuLabel" variant="secondary" tabindex="-1" />
        <Button v-for="action in actions" :key="action.key" :icon="action.icon" tabindex="-1">{{ action.label }}</Button>
      </div>
    </div>

    <Button
      v-if="primary"
      variant="primary"
      :class="{ grow }"
      :icon="primary.icon"
      :to="primary.to"
      :loading="primary.loading"
      @click="run(primary)"
    >
      {{ primary.label }}
    </Button>

    <div v-if="$slots.fixed" ref="fixedEl" class="order-last flex basis-full flex-wrap items-center gap-2 md:order-none md:basis-auto">
      <slot name="fixed" />
    </div>

    <Tooltip v-for="action in visible" :key="action.key" :text="action.tip ?? ''" :disabled="!action.tip">
      <Button
        :icon="action.icon"
        :to="action.to"
        :loading="action.loading"
        :disabled="action.disabled"
        :variant="action.danger ? 'danger' : 'secondary'"
        @click="run(action)"
      >
        {{ action.label }}
      </Button>
    </Tooltip>

    <Menu v-if="hasMenu">
      <template #trigger>
        <IconButton :icon="IconEllipsisVertical" :label="menuLabel" variant="secondary" />
      </template>
      <MenuItem
        v-for="action in overflow"
        :key="action.key"
        :icon="action.icon"
        :disabled="action.disabled"
        :danger="action.danger"
        @select="action.to ? $router.push(action.to) : run(action)"
      >
        {{ action.menuLabel ?? action.label }}
      </MenuItem>
      <MenuSeparator v-if="overflow.length && $slots.menu" />
      <slot name="menu" />
    </Menu>
  </div>
</template>
