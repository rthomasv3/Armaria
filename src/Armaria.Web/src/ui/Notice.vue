<script setup>
import IconInfo from '~icons/lucide/info';
import Icon from './Icon.vue';

// A quiet note about the page (the Downloads page's install notice): an icon, a short
// `title` and the explanation (default slot) as plain text on the page, no panel, so its
// only edge is the page's left one. The text keeps a reading width (max-w-152). `#action`
// (a button) under the text. It goes right under the page's header, in one group with it.
// Not for errors, which stay with what failed.
defineProps({
  title: { type: String, required: true },
  icon: { type: [Object, Function], default: IconInfo },
});
</script>

<template>
  <div class="flex max-w-152 items-start gap-2.5" role="note">
    <Icon :icon="icon" class="mt-0.5 shrink-0 text-accent" />
    <div class="flex min-w-0 flex-col gap-0.5">
      <p class="text-label">{{ title }}</p>
      <div class="text-secondary"><slot /></div>
      <div v-if="$slots.action" class="pt-2">
        <slot name="action" />
      </div>
    </div>
  </div>
</template>
