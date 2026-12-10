<script setup>
import { computed, ref, useAttrs } from 'vue';
import IconX from '~icons/lucide/x';
import { controlHeight, controlSquare, isSize } from './controls.js';
import { useField } from './field.js';
import Icon from './Icon.vue';

defineOptions({ inheritAttrs: false });

// A single-line text input. Other attributes (type, placeholder, autocomplete,
// inputmode...) go to the <input>. Inside a <Field> it takes the field's id.
// A search field (type="search") is a text field with the search role and the keyboard's
// Search key: the browser's own search field would add its tiny clear button and empty
// itself on Escape, which in a panel or dialog must only close it (Escape never clears).
// `clearable`: an × at the end while there's text, the field's full height (a touch-sized
// target); it empties the field and keeps the focus there, and emits `clear`.
const model = defineModel({ type: String, default: '' });

const props = defineProps({
  size: { type: String, default: 'md', validator: isSize },
  icon: { type: [Object, Function], default: null },
  invalid: { type: Boolean, default: false },
  clearable: { type: Boolean, default: false },
});

const emit = defineEmits(['clear']);

const attrs = useAttrs();
const inputAttrs = computed(() =>
  attrs.type === 'search' ? { role: 'searchbox', enterkeyhint: 'search', ...attrs, type: 'text' } : attrs,
);

const field = useField();
const isInvalid = computed(() => props.invalid || Boolean(field?.invalid.value));

const input = ref(null);
function clear() {
  model.value = '';
  input.value?.focus();
  emit('clear');
}

defineExpose({
  focus: (options) => input.value?.focus(options),
  select: () => input.value?.select(),
});
</script>

<template>
  <div
    class="flex min-w-0 items-center gap-2 rounded-control bg-control pl-3 text-body text-on-surface has-disabled:opacity-40 has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-accent"
    :class="[controlHeight[size], isInvalid ? 'outline-2 -outline-offset-2 outline-danger' : '', clearable && model ? 'pr-0' : 'pr-3']"
  >
    <Icon v-if="icon" :icon="icon" class="text-on-frame-muted" />
    <input
      ref="input"
      v-model="model"
      :id="field?.id"
      :aria-describedby="field?.describedBy.value"
      :aria-invalid="isInvalid || undefined"
      class="h-full min-w-0 flex-1 bg-transparent outline-none placeholder:text-on-frame-muted"
      v-bind="inputAttrs"
    />
    <button
      v-if="clearable && model"
      type="button"
      aria-label="Clear"
      class="inline-flex shrink-0 items-center justify-center rounded-control text-on-frame-muted transition-colors duration-fast ease-standard hover:text-on-surface focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-accent"
      :class="controlSquare[size]"
      @click="clear"
    >
      <Icon :icon="IconX" />
    </button>
  </div>
</template>
