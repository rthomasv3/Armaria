<script setup>
import { computed, ref } from 'vue';
import { ComboboxAnchor, ComboboxContent, ComboboxInput, ComboboxItem, ComboboxPortal, ComboboxRoot, ComboboxViewport } from 'reka-ui';
import IconPlus from '~icons/lucide/plus';
import IconX from '~icons/lucide/x';
import { useField } from './field.js';
import Icon from './Icon.vue';

// A list of short names (genres, tags) as chips, with a field to add more. Typing shows
// "Add “…”" first, then matching `suggestions` (names already in use, so "Sci-Fi"
// doesn't appear beside "Science Fiction"); Enter picks the highlighted one, the arrows
// move. A comma also adds what's typed, Backspace in the empty field removes the last
// chip, and leaving the field keeps what was typed. Names are kept once, ignoring case.
// Inside a <Field> the text field takes the field's id; outside, `label` names it.
// A chip's remove button is small to look at, but its touch area is 44px tall.
const model = defineModel({ type: Array, default: () => [] });

const props = defineProps({
  suggestions: { type: Array, default: () => [] },
  placeholder: { type: String, default: null },
  label: { type: String, default: null },
  maxlength: { type: Number, default: null },
  invalid: { type: Boolean, default: false },
});

const maxSuggestions = 8;
const field = useField();
const isInvalid = computed(() => props.invalid || Boolean(field?.invalid.value));
const text = ref('');
const open = ref(false);
const content = ref(null);
const input = ref(null);

const has = (name) => model.value.some((chip) => chip.toLowerCase() === name.toLowerCase());

const typed = computed(() => text.value.trim());
const matches = computed(() => {
  const needle = typed.value.toLowerCase();
  if (!needle) {
    return [];
  }
  const found = props.suggestions.filter((name) => name.toLowerCase().includes(needle) && !has(name));
  // Names that start with what's typed come first.
  found.sort((a, b) => Number(!a.toLowerCase().startsWith(needle)) - Number(!b.toLowerCase().startsWith(needle)));
  return found.slice(0, maxSuggestions);
});
// "Add “…”" unless it's already a chip or exactly one of the suggestions.
const addable = computed(() => typed.value && !has(typed.value) && !matches.value.some((name) => name.toLowerCase() === typed.value.toLowerCase()));
const showList = computed(() => open.value && (addable.value || matches.value.length > 0));

function add(name) {
  const clean = name.trim();
  if (clean && !has(clean)) {
    model.value = [...model.value, clean];
  }
  text.value = '';
}

// Picked from the list with the pointer: back to typing.
function pick(name) {
  add(name);
  input.value?.$el?.focus();
}

function remove(index) {
  model.value = model.value.filter((_, i) => i !== index);
}

// Typed text (several, when pasted with commas) becomes chips.
function commit() {
  text.value.split(',').forEach(add);
}

function onKeydown(event) {
  if (event.isComposing) {
    return;
  }
  if (event.key === ',') {
    event.preventDefault();
    commit();
  } else if (event.key === 'Enter' && !event.defaultPrevented) {
    // Nothing highlighted (the list is closed): add what's typed.
    event.preventDefault();
    commit();
  } else if (event.key === 'Backspace' && text.value === '' && model.value.length) {
    remove(model.value.length - 1);
  }
}

function onBlur(event) {
  const into = event.relatedTarget;
  const list = content.value?.$el;
  if (!(into instanceof Node && list instanceof Node && list.contains(into))) {
    commit();
  }
}

const itemClasses =
  'flex h-control-md cursor-default pointer-fine:h-control-sm items-center gap-2 rounded-control px-3 text-body outline-none select-none data-highlighted:bg-control-hover';
</script>

<template>
  <ComboboxRoot v-model:open="open" ignore-filter :reset-search-term-on-blur="false" :reset-search-term-on-select="false">
    <ComboboxAnchor
      class="flex min-h-control-md flex-wrap items-center gap-1.5 rounded-control bg-control px-1.5 py-1.5 text-body text-on-surface has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-accent"
      :class="isInvalid ? 'outline-2 -outline-offset-2 outline-danger' : ''"
    >
      <span v-for="(chip, index) in model" :key="chip" class="inline-flex h-8 max-w-full min-w-0 items-center gap-0.5 rounded-control bg-raised pr-0.5 pl-2.5 shadow-xs">
        <span class="ellipsis">{{ chip }}</span>
        <button
          type="button"
          class="relative grid size-7 shrink-0 place-items-center rounded-control text-on-frame-muted before:absolute before:-inset-x-1 before:-inset-y-2 hover:bg-control-hover hover:text-on-surface pointer-fine:before:hidden"
          :aria-label="`Remove ${chip}`"
          @click="remove(index)"
        >
          <Icon :icon="IconX" class="text-sm" />
        </button>
      </span>
      <ComboboxInput
        ref="input"
        v-model="text"
        :id="field?.id"
        :aria-label="label ?? undefined"
        :aria-describedby="field?.describedBy.value"
        :aria-invalid="isInvalid || undefined"
        :placeholder="model.length ? undefined : placeholder ?? undefined"
        :maxlength="maxlength ?? undefined"
        autocomplete="off"
        class="h-8 min-w-24 flex-1 bg-transparent px-1.5 outline-none placeholder:text-on-frame-muted"
        @keydown="onKeydown"
        @blur="onBlur"
      />
    </ComboboxAnchor>
    <ComboboxPortal>
      <ComboboxContent
        v-if="showList"
        ref="content"
        position="popper"
        :side-offset="4"
        class="z-50 max-h-(--reka-combobox-content-available-height) min-w-(--reka-combobox-trigger-width) overflow-hidden rounded-card bg-popover text-on-surface shadow-lg ring-1 ring-popover-edge"
      >
        <ComboboxViewport class="p-1">
          <ComboboxItem v-if="addable" :value="`add:${typed}`" :text-value="typed" :class="itemClasses" @select.prevent="pick(typed)">
            <Icon :icon="IconPlus" class="text-on-frame-muted" />
            <span class="ellipsis">Add “{{ typed }}”</span>
          </ComboboxItem>
          <ComboboxItem v-for="name in matches" :key="name" :value="name" :class="itemClasses" @select.prevent="pick(name)">
            <span class="w-5" aria-hidden="true" />
            <span class="ellipsis">{{ name }}</span>
          </ComboboxItem>
        </ComboboxViewport>
      </ComboboxContent>
    </ComboboxPortal>
  </ComboboxRoot>
</template>
