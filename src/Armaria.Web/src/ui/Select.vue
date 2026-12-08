<script setup>
import { computed } from 'vue';
import {
  SelectContent,
  SelectGroup,
  SelectIcon,
  SelectItem,
  SelectItemIndicator,
  SelectItemText,
  SelectLabel,
  SelectPortal,
  SelectRoot,
  SelectSeparator,
  SelectTrigger,
  SelectValue,
  SelectViewport,
} from 'reka-ui';
import IconCheck from '~icons/lucide/check';
import IconChevronDown from '~icons/lucide/chevron-down';
import { controlHeight, isSize } from './controls.js';
import { useField } from './field.js';
import Icon from './Icon.vue';

// Pick one of a few options: [{ value, label, group }]. Options with a `group` are listed
// under its name, in the order the groups first appear; options without one that follow
// a group come after a line. Inside a <Field> it takes the
// field's id. Without a Field (a toolbar's sort control), `prefix` shows what it
// picks ("Sort" reads "Sort: Title") and `label` is its accessible name.
const model = defineModel({ type: [String, Number], default: null });

const props = defineProps({
  options: { type: Array, required: true },
  size: { type: String, default: 'md', validator: isSize },
  placeholder: { type: String, default: 'Choose…' },
  label: { type: String, default: null },
  prefix: { type: String, default: null },
  disabled: { type: Boolean, default: false },
  // Fill the container's width (a row of form controls) instead of fitting the text.
  fill: { type: Boolean, default: false },
  // Fill the width only on phones (under 48rem), fitting the text from there up (an action
  // row that stacks its controls full width on phones).
  fillNarrow: { type: Boolean, default: false },
});

// Runs of options with the same group, in order; options without one form groups with no name.
const sections = computed(() => {
  const list = [];
  for (const option of props.options) {
    const group = option.group ?? null;
    if (list.length === 0 || list[list.length - 1].group !== group) {
      list.push({ group, options: [] });
    }
    list[list.length - 1].options.push(option);
  }
  return list;
});

const field = useField();
const invalid = computed(() => Boolean(field?.invalid.value));
const triggerClasses = computed(() => [
  'inline-flex min-w-0 items-center justify-between gap-2 rounded-control bg-control px-3 text-body text-on-surface',
  'transition-colors duration-fast ease-standard hover:bg-control-hover disabled:opacity-40',
  'data-placeholder:text-on-frame-muted data-placeholder:hover:text-on-surface',
  invalid.value ? 'outline-2 -outline-offset-2 outline-danger' : '',
  controlHeight[props.size],
  // Filling a row, its text never decides how wide the row must be (it ellipsizes).
  props.fill ? 'w-full contain-inline-size' : '',
  props.fillNarrow && !props.fill ? 'w-full contain-inline-size md:w-auto md:contain-none' : '',
]);
</script>

<template>
  <SelectRoot v-model="model" :disabled="disabled">
    <SelectTrigger
      :id="field?.id"
      :aria-label="label ?? undefined"
      :aria-describedby="field?.describedBy.value"
      :aria-invalid="invalid || undefined"
      :class="triggerClasses"
    >
      <!-- min-w-0: a clipped flex item doesn't shrink on its own, so a long value would spill out. -->
      <span class="min-w-0 ellipsis">
        <span v-if="prefix" class="text-on-frame-muted">{{ prefix }}: </span>
        <SelectValue :placeholder="placeholder" />
      </span>
      <SelectIcon class="shrink-0 text-on-frame-muted">
        <Icon :icon="IconChevronDown" />
      </SelectIcon>
    </SelectTrigger>
    <SelectPortal>
      <SelectContent
        position="popper"
        :side-offset="4"
        class="z-50 max-h-(--reka-select-content-available-height) min-w-(--reka-select-trigger-width) overflow-hidden rounded-card bg-popover text-on-surface shadow-lg ring-1 ring-popover-edge"
      >
        <SelectViewport class="p-1">
          <SelectGroup v-for="(section, i) in sections" :key="i" :class="i > 0 && section.group ? 'mt-1' : ''">
            <SelectSeparator v-if="i > 0 && !section.group" class="mx-2 my-1 border-t border-popover-edge" />
            <SelectLabel v-if="section.group" class="flex h-8 items-end pb-1 pl-9 text-secondary">{{ section.group }}</SelectLabel>
            <SelectItem
              v-for="option in section.options"
              :key="option.value"
              :value="option.value"
              class="flex h-control-md cursor-default pointer-fine:h-control-sm items-center gap-2 rounded-control pr-3 pl-2 text-body outline-none select-none data-highlighted:bg-control-hover"
            >
              <span class="flex w-5 justify-center">
                <SelectItemIndicator><Icon :icon="IconCheck" class="text-accent" /></SelectItemIndicator>
              </span>
              <SelectItemText>{{ option.label }}</SelectItemText>
            </SelectItem>
          </SelectGroup>
        </SelectViewport>
      </SelectContent>
    </SelectPortal>
  </SelectRoot>
</template>
