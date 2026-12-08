<script setup>
import { onBeforeUnmount, ref } from 'vue';
import IconCheck from '~icons/lucide/check';
import IconCopy from '~icons/lucide/copy';
import Button from './Button.vue';

// Something to copy into another device or app (an e-reader's password and addresses): the
// `label`, the `value` on a control-coloured panel (a tap selects all of it) and Copy, which
// says "Copied" for a moment. `large`: bigger type, for something read off the screen and
// typed in by hand. Copying works over plain HTTP too: without the clipboard API (which
// needs HTTPS) it selects the text and copies the selection.
const props = defineProps({
  label: { type: String, required: true },
  value: { type: String, required: true },
  large: { type: Boolean, default: false },
});

const text = ref(null);
const copied = ref(false);
let timer = 0;

async function copy() {
  let done = false;
  try {
    await navigator.clipboard.writeText(props.value);
    done = true;
  } catch {
    done = copySelection();
  }
  if (done) {
    copied.value = true;
    clearTimeout(timer);
    timer = setTimeout(() => (copied.value = false), 2000);
  }
}

function copySelection() {
  const range = document.createRange();
  range.selectNodeContents(text.value);
  const selection = window.getSelection();
  selection.removeAllRanges();
  selection.addRange(range);
  try {
    return document.execCommand('copy');
  } catch {
    return false;
  }
}

onBeforeUnmount(() => clearTimeout(timer));
</script>

<template>
  <div class="flex flex-col gap-2">
    <p class="text-label">{{ label }}</p>
    <div class="flex items-center gap-3 rounded-control bg-control py-2 pr-2 pl-3">
      <span ref="text" class="min-w-0 flex-1 select-all break-words" :class="large ? 'text-subheading' : 'text-body'">{{ value }}</span>
      <Button size="sm" variant="ghost" :icon="copied ? IconCheck : IconCopy" :aria-label="`Copy ${label}`" @click="copy">
        {{ copied ? 'Copied' : 'Copy' }}
      </Button>
    </div>
  </div>
</template>
