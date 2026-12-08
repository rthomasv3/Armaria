<script setup>
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import IconArrowDownWideNarrow from '~icons/lucide/arrow-down-wide-narrow';
import IconArrowUpNarrowWide from '~icons/lucide/arrow-up-narrow-wide';
import IconSearch from '~icons/lucide/search';
import IconSlidersHorizontal from '~icons/lucide/sliders-horizontal';
import Button from '@/ui/Button.vue';
import Dialog from '@/ui/Dialog.vue';
import Field from '@/ui/Field.vue';
import IconButton from '@/ui/IconButton.vue';
import Select from '@/ui/Select.vue';
import TextInput from '@/ui/TextInput.vue';
import { changeView, groupLabels, orderLabels, sortOptions } from './browseView.js';

// A book grid's controls: the filter box, genre and tag filters, sort, direction and
// group, on one row. Where they don't all fit (phones, narrow tablets, a long genre
// picked): the filter box and one "Sort and group" button whose dialog holds the rest. Emits `change` with the view fields that changed.
const props = defineProps({
  view: { type: Object, required: true },
  // What the grid is of (browseView.js makeContext): which sorts and groupings exist.
  context: { type: Object, required: true },
  // { genres: [{ name, count }], tags: [...] }, or null while loading / unavailable.
  facets: { type: Object, default: null },
});

const emit = defineEmits(['change']);

// Select items can't have an empty value, so "All" is this.
const all = '*';

const groupOptions = computed(() => props.context.groupings.map((value) => ({ value, label: groupLabels[value] })));
// One grouping (a Comics library's series tiles): no Group control.
const canGroup = computed(() => props.context.groupings.length > 1);
const dialogTitle = computed(() => (canGroup.value ? 'Sort and group' : 'Sort'));
const facetOptions = (items) => [{ value: all, label: 'All' }, ...(items ?? []).map((item) => ({ value: item.name, label: item.name }))];
const genreOptions = computed(() => facetOptions(props.facets?.genres));
const tagOptions = computed(() => facetOptions(props.facets?.tags));
const hasGenres = computed(() => (props.facets?.genres?.length ?? 0) > 0);
const hasTags = computed(() => (props.facets?.tags?.length ?? 0) > 0);

// The filter box updates the URL a moment after typing stops.
const text = ref(props.view.q ?? '');
watch(
  () => props.view.q,
  (q) => {
    if ((q ?? '') !== text.value.trim()) {
      text.value = q ?? '';
    }
  },
);
let typing = 0;
watch(text, (value) => {
  clearTimeout(typing);
  typing = setTimeout(() => {
    const q = value.trim() || null;
    if (q !== props.view.q) {
      emit('change', { q });
    }
  }, 250);
});

const ascending = computed(() => props.view.order === 'asc');
const orderLabel = computed(() => `Order: ${orderLabels[props.view.sort][props.view.order]}`);

function pick(field, value) {
  emit('change', { [field]: value === all ? null : value });
}

// Whether the controls fit beside a filter box of its least width: measured from the copy
// (probe), again when the row or the copy (a longer value picked) changes size.
const row = ref(null);
const probe = ref(null);
const setProbe = (el) => (probe.value = el);
const compact = ref(false);
function measure() {
  if (row.value && probe.value) {
    // Fractional widths, and a pixel to spare (as ActionBar).
    compact.value = probe.value.getBoundingClientRect().width > row.value.getBoundingClientRect().width - 1;
  }
}
let observer = null;
onMounted(() => {
  observer = new ResizeObserver(measure);
  observer.observe(row.value);
  observer.observe(probe.value);
  measure();
  document.fonts?.ready.then(measure);
});
onBeforeUnmount(() => observer?.disconnect());

// The dialog edits a copy; Apply sends it.
const dialogOpen = ref(false);
const draft = ref(props.view);
const draftOrderOptions = computed(() =>
  ['asc', 'desc'].map((value) => ({ value, label: orderLabels[draft.value.sort][value] })),
);

function openDialog() {
  draft.value = { ...props.view };
  dialogOpen.value = true;
}

function editDraft(field, value) {
  draft.value = changeView(draft.value, { [field]: value === all ? null : value }, props.context);
}

function apply() {
  const { sort, order, group, genre, tag } = draft.value;
  emit('change', { sort, order, group, genre, tag });
  dialogOpen.value = false;
}
</script>

<template>
  <div class="flex flex-col gap-3">
    <!-- One row: the filter box (18rem, giving way to whatever room is left), the controls at
         the right end. When they'd leave it less than 14rem, they go into the "Sort and
         group" dialog, whose button takes their place. -->
    <div ref="row" class="relative flex items-center gap-3">
      <div class="w-72 min-w-0">
        <TextInput v-model="text" :icon="IconSearch" type="search" clearable placeholder="Filter" aria-label="Filter by title, author or series" />
      </div>

      <!-- The second copy is the controls at their natural width, out of sight, measured
           against the row (with the filter box's least width before them). -->
      <div
        v-for="copy in compact ? [true] : [false, true]"
        :key="String(copy)"
        :class="copy ? 'pointer-events-none invisible absolute top-0 left-0 h-0 w-0 overflow-hidden' : 'ml-auto flex flex-none items-center gap-3'"
        :aria-hidden="copy || undefined"
        :inert="copy || undefined"
      >
        <div :ref="copy ? setProbe : undefined" class="flex items-center gap-3" :class="copy ? 'w-max' : ''">
          <div v-if="copy" class="w-56 flex-none" />
          <Select
            v-if="hasGenres"
            :model-value="view.genre ?? all"
            :options="genreOptions"
            prefix="Genre"
            label="Genre"
            @update:model-value="pick('genre', $event)"
          />
          <Select
            v-if="hasTags"
            :model-value="view.tag ?? all"
            :options="tagOptions"
            prefix="Tag"
            label="Tag"
            @update:model-value="pick('tag', $event)"
          />
          <div class="flex items-center gap-1">
            <Select
              :model-value="view.sort"
              :options="sortOptions(view.group, context)"
              prefix="Sort"
              label="Sort by"
              @update:model-value="emit('change', { sort: $event })"
            />
            <IconButton
              :icon="ascending ? IconArrowUpNarrowWide : IconArrowDownWideNarrow"
              :label="orderLabel"
              @click="emit('change', { order: ascending ? 'desc' : 'asc' })"
            />
          </div>
          <Select
            v-if="canGroup"
            :model-value="view.group"
            :options="groupOptions"
            prefix="Group"
            label="Group by"
            @update:model-value="emit('change', { group: $event })"
          />
        </div>
      </div>

      <Button v-if="compact" class="ml-auto" :icon="IconSlidersHorizontal" @click="openDialog">{{ dialogTitle }}</Button>
    </div>

    <Dialog v-model:open="dialogOpen" :title="dialogTitle" action="Apply" @action="apply">
      <div class="flex flex-col gap-5">
        <Field label="Sort by">
          <Select :model-value="draft.sort" :options="sortOptions(draft.group, context)" @update:model-value="editDraft('sort', $event)" />
        </Field>
        <Field label="Order">
          <!-- Keyed by the sort: the same value gets new words ("A to Z" / "Oldest first"). -->
          <Select :key="draft.sort" :model-value="draft.order" :options="draftOrderOptions" @update:model-value="editDraft('order', $event)" />
        </Field>
        <Field v-if="canGroup" label="Group by">
          <Select :model-value="draft.group" :options="groupOptions" @update:model-value="editDraft('group', $event)" />
        </Field>
        <Field v-if="hasGenres" label="Genre">
          <Select :model-value="draft.genre ?? all" :options="genreOptions" @update:model-value="editDraft('genre', $event)" />
        </Field>
        <Field v-if="hasTags" label="Tag">
          <Select :model-value="draft.tag ?? all" :options="tagOptions" @update:model-value="editDraft('tag', $event)" />
        </Field>
      </div>
    </Dialog>
  </div>
</template>
