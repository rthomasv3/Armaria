<script setup>
import { ref } from 'vue';

// Tabs in a panel's header, in place of its title (the reader's Contents and Bookmarks):
// side by side across the header, the picked one raised and
// bold, like a SegmentedControl. `v-model`, `tabs` [{ value, label }], `label` (the list's
// accessible name), `idPrefix`: each tab is `${idPrefix}-tab-${value}` and controls
// `${idPrefix}-panel`, the element the caller gives role="tabpanel", that id and
// aria-labelledby the picked tab's id. ← → (Home, End) move to a tab and pick it.
const model = defineModel({ type: String, required: true });

const props = defineProps({
  tabs: { type: Array, required: true },
  label: { type: String, required: true },
  idPrefix: { type: String, required: true },
});

const list = ref(null);

function onKey(event) {
  const at = props.tabs.findIndex((tab) => tab.value === model.value);
  const last = props.tabs.length - 1;
  const moves = { ArrowRight: Math.min(last, at + 1), ArrowLeft: Math.max(0, at - 1), Home: 0, End: last };
  if (!(event.key in moves)) {
    return;
  }
  event.preventDefault();
  model.value = props.tabs[moves[event.key]].value;
  list.value?.querySelectorAll('[role=tab]')[moves[event.key]]?.focus();
}
</script>

<template>
  <div ref="list" role="tablist" :aria-label="label" class="flex h-control-md min-w-0 flex-1 gap-0.5 rounded-control bg-control p-0.5" @keydown="onKey">
    <button
      v-for="tab in tabs"
      :id="`${idPrefix}-tab-${tab.value}`"
      :key="tab.value"
      type="button"
      role="tab"
      :aria-selected="tab.value === model"
      :aria-controls="`${idPrefix}-panel`"
      :tabindex="tab.value === model ? 0 : -1"
      class="group grid min-w-0 flex-1 place-items-center rounded-control px-2.5 text-body whitespace-nowrap text-on-surface transition-colors duration-fast ease-standard hover:bg-control-hover aria-selected:bg-raised aria-selected:shadow-sm"
      @click="model = tab.value"
    >
      <span class="invisible col-start-1 row-start-1 font-semibold" aria-hidden="true">{{ tab.label }}</span>
      <span class="col-start-1 row-start-1 group-aria-selected:font-semibold">{{ tab.label }}</span>
    </button>
  </div>
</template>
