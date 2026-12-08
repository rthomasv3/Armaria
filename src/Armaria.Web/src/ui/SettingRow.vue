<script setup>
// One setting in a settings panel (the reader's): its `label` in a column of its own and
// its control (the default slot) beside it, so the controls of a panel start at one edge.
// `wide` controls (a segmented control, a select, a slider) fill the rest of the row;
// others sit at its right end. In a panel (an `@container`) under 21.5rem wide, every
// wide control goes under its label at full width, all together, so the rows match: the
// widest (Margins, with room for its pick in bold) needs about 21.1rem beside a label.
// Any control that still doesn't fit wraps under its label rather than being squeezed.
defineProps({
  label: { type: String, required: true },
  wide: { type: Boolean, default: false },
});
</script>

<template>
  <div class="flex min-h-control-md flex-wrap items-center gap-x-3 gap-y-2">
    <span class="label text-body">{{ label }}</span>
    <div :class="wide ? 'wide flex grow basis-0' : 'ml-auto flex'">
      <slot />
    </div>
  </div>
</template>

<style scoped>
/* Wide enough for the longest label ("Line spacing"), so every row's control lines up. */
.label {
  flex: none;
  width: 6.5rem;
}

@container (width < 21.5rem) {
  .wide {
    flex-basis: 100%;
  }
}
</style>
