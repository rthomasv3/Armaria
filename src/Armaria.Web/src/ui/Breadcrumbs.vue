<script setup>
import { computed } from 'vue';
import IconChevronRight from '~icons/lucide/chevron-right';
import Icon from './Icon.vue';
import Tooltip from './Tooltip.vue';

// Where a page is, on one line (the header on wide screens): `items` [{ key, label, href,
// link }], the last one the page itself (not a link). Earlier ones are links unless `link`
// is false (somewhere already on screen, like Settings beside its tabs). A click emits `go`
// with the item; clicks that open a new tab or window are left to the browser. More than
// five fold their middle into "…", whose tooltip names them. Each earlier step is cut off
// at 12rem, and when the line is short they give way first (down to 3rem each) so the
// page's own name keeps as much as it can.
const props = defineProps({
  items: { type: Array, required: true },
});
const emit = defineEmits(['go']);

const shown = computed(() => {
  const items = props.items;
  if (items.length <= 5) {
    return items;
  }
  const folded = items.slice(1, -3);
  return [
    items[0],
    { key: '…', label: '…', folded: folded.map((item) => item.label).join(' › ') },
    ...items.slice(-3),
  ];
});

function click(event, item) {
  if (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
    return;
  }
  event.preventDefault();
  emit('go', item);
}
</script>

<template>
  <nav aria-label="Breadcrumb" class="min-w-0">
    <ol class="flex min-w-0 items-center gap-1.5 text-body">
      <li
        v-for="(item, index) in shown"
        :key="item.key"
        class="flex min-w-0 items-center gap-1.5"
        :class="index === shown.length - 1 || item.folded ? '' : 'min-w-12 shrink-8'"
      >
        <!-- No chevron before a page with no name (still loading, or not there). -->
        <Icon v-if="index > 0 && item.label" :icon="IconChevronRight" class="shrink-0 text-on-frame-muted" />
        <span v-if="index === shown.length - 1" aria-current="page" class="min-w-0 ellipsis font-semibold text-on-surface">{{ item.label }}</span>
        <Tooltip v-else-if="item.folded" :text="item.folded">
          <span class="text-on-frame-muted" tabindex="0">…</span>
        </Tooltip>
        <a
          v-else-if="item.link !== false"
          :href="item.href"
          class="min-w-0 max-w-48 ellipsis text-on-frame-muted transition-colors duration-fast ease-standard hover:text-on-surface"
          @click="click($event, item)"
        >{{ item.label }}</a>
        <span v-else class="min-w-0 max-w-48 ellipsis text-on-frame-muted">{{ item.label }}</span>
      </li>
    </ol>
  </nav>
</template>
