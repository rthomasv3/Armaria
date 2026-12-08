<script setup>
// A placeholder shape while content loads. Size it with classes from the caller
// (h-4 w-40, aspect-2/3...) inside a shared state component; it pulses unless
// reduced motion is on.
</script>

<template>
  <div class="animate-pulse rounded-control bg-skeleton" aria-hidden="true" />
</template>
