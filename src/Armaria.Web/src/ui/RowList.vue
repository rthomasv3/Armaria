<script setup>
import { nextTick, ref, useId } from 'vue';
import IconPlus from '~icons/lucide/plus';
import IconX from '~icons/lucide/x';
import Button from './Button.vue';
import IconButton from './IconButton.vue';

// A labelled list of rows that can be added to and removed (a book's contributors or
// series). The #row slot draws one item's controls ({ item, index, label }: `label` names
// the row for screen readers, "Contributor 2") as items of a wrapping row that ends with
// the remove button, so their own classes decide how a row wraps on a phone. Add
// (`addLabel`) appends `create()`'s new item and moves focus into it. Items are objects,
// changed in place by the row's controls.
const model = defineModel({ type: Array, default: () => [] });

const props = defineProps({
  label: { type: String, required: true },
  // One item's name, for "Contributor 2" and "Remove contributor 2".
  itemLabel: { type: String, required: true },
  addLabel: { type: String, required: true },
  create: { type: Function, required: true },
  hint: { type: String, default: null },
  error: { type: String, default: null },
});

const id = useId();
const rowsEl = ref(null);

// Rows keep their DOM (and focus) when another row is removed.
const keys = new WeakMap();
let nextKey = 0;
function keyOf(item) {
  if (!keys.has(item)) {
    keys.set(item, ++nextKey);
  }
  return keys.get(item);
}

const rowLabel = (index) => `${props.itemLabel} ${index + 1}`;

async function add() {
  model.value = [...model.value, props.create()];
  await nextTick();
  const rows = rowsEl.value?.children;
  rows?.[rows.length - 1]?.querySelector('input, button')?.focus();
}

function remove(index) {
  model.value = model.value.filter((_, i) => i !== index);
}
</script>

<template>
  <fieldset class="flex min-w-0 flex-col gap-2" :aria-describedby="error ? `${id}-error` : hint ? `${id}-hint` : undefined">
    <!-- A legend sits outside the fieldset's flex layout, so it takes a margin, not the gap. -->
    <legend class="mb-2 text-label">{{ label }}</legend>
    <!-- Wider apart than a row's own controls, so a row that wraps on a phone still reads as one. -->
    <div v-if="model.length" ref="rowsEl" class="flex flex-col gap-4">
      <!-- The remove button wraps along with the row's own controls, so the row's slot
           decides the phone layout (e.g. the name alone on the first line, role and remove
           on the second). -->
      <div v-for="(item, index) in model" :key="keyOf(item)" class="flex flex-wrap items-start gap-2" role="group" :aria-label="rowLabel(index)">
        <slot name="row" :item="item" :index="index" :label="rowLabel(index)" />
        <IconButton :icon="IconX" :label="`Remove ${rowLabel(index).toLowerCase()}`" @click="remove(index)" />
      </div>
    </div>
    <p v-if="error" :id="`${id}-error`" class="text-secondary text-danger">{{ error }}</p>
    <p v-else-if="hint" :id="`${id}-hint`" class="text-secondary">{{ hint }}</p>
    <div>
      <Button variant="ghost" :icon="IconPlus" @click="add">{{ addLabel }}</Button>
    </div>
  </fieldset>
</template>
