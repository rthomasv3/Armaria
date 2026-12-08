<script setup>
import { computed, nextTick, onMounted, ref, watch } from 'vue';
import { useField } from './field.js';

defineOptions({ inheritAttrs: false });

// Multi-line text (a description). It grows with its text from `rows` lines up to
// about 20 lines, then scrolls. Other attributes (maxlength, placeholder...) go to the
// <textarea>. Inside a <Field> it takes the field's id.
const model = defineModel({ type: String, default: '' });

const props = defineProps({
  rows: { type: Number, default: 4 },
  invalid: { type: Boolean, default: false },
});

const field = useField();
const isInvalid = computed(() => props.invalid || Boolean(field?.invalid.value));
const area = ref(null);

// Sized from its content in script rather than CSS `field-sizing`, which not every
// browser has yet.
function fit() {
  const el = area.value;
  if (el) {
    el.style.height = 'auto';
    el.style.height = `${el.scrollHeight}px`;
  }
}

watch(model, () => nextTick(fit));
onMounted(fit);
</script>

<template>
  <div
    class="flex rounded-control bg-control text-body text-on-surface has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-accent"
    :class="isInvalid ? 'outline-2 -outline-offset-2 outline-danger' : ''"
  >
    <textarea
      ref="area"
      v-model="model"
      :id="field?.id"
      :rows="rows"
      :aria-describedby="field?.describedBy.value"
      :aria-invalid="isInvalid || undefined"
      class="max-h-[20lh] min-w-0 flex-1 resize-none bg-transparent px-3 py-2.5 outline-none placeholder:text-on-frame-muted"
      v-bind="$attrs"
    />
  </div>
</template>
