<script setup>
// A heading and its content with a fixed gap. #aside sits after the heading (a count,
// a link); #actions sits at the far right (a row's arrow buttons).
// `size` sm is the step-down heading for sections under another title (inside a dialog
// or a Settings tab); `level` is the heading level (2, or 3 under a dialog's or tab's h2).
defineProps({
  title: { type: String, default: null },
  size: { type: String, default: 'md', validator: (v) => v === 'md' || v === 'sm' },
  level: { type: Number, default: 2 },
});
</script>

<template>
  <section class="flex flex-col gap-5">
    <div v-if="title || $slots.actions" class="flex flex-wrap items-baseline gap-x-3 gap-y-1">
      <component :is="`h${level}`" v-if="title" :class="size === 'sm' ? 'text-subheading' : 'text-heading'">{{ title }}</component>
      <span v-if="$slots.aside" class="text-secondary"><slot name="aside" /></span>
      <div v-if="$slots.actions" class="ml-auto flex items-center gap-1.5 self-center">
        <slot name="actions" />
      </div>
    </div>
    <slot />
  </section>
</template>
