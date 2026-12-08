<script setup>
import AppMark from './AppMark.vue';

// The signed-out screens (sign-in, setup): the app's mark and name above one centered
// card, no navigation. On phones the card fills the width.
defineProps({
  title: { type: String, required: true },
});
</script>

<template>
  <div class="flex min-h-dvh flex-col items-center gap-8 bg-frame px-4 py-12 md:justify-center md:py-16">
    <AppMark />
    <section class="flex w-full max-w-sm flex-col gap-6 rounded-dialog bg-surface p-6 shadow-sm md:p-8">
      <h1 class="text-heading">{{ title }}</h1>
      <slot />
    </section>
  </div>
</template>
