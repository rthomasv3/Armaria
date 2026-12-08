<script setup>
// A filter that's on or off (search's Books / Authors / Series). On is accent-tinted with
// accent text, like most chip systems; off is a grey outline. The size doesn't change
// between the two, so a row of them never shifts.
defineProps({
  pressed: { type: Boolean, default: false },
});

const emit = defineEmits(['toggle']);
</script>

<template>
  <button
    type="button"
    :aria-pressed="pressed"
    class="inline-flex h-control-sm shrink-0 items-center rounded-control px-control-pad-sm text-body ring-1 transition-colors duration-fast ease-standard ring-inset select-none"
    :class="
      pressed
        ? 'bg-accent/12 text-accent ring-accent/40 hover:bg-accent/18'
        : 'text-on-frame-muted ring-seam hover:bg-control hover:text-on-surface'
    "
    @click="emit('toggle')"
  >
    <slot />
  </button>
</template>
