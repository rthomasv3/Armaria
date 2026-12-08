<script setup>
import Skeleton from './Skeleton.vue';

// A book card that hasn't loaded yet, exactly a BookCard's height: the 2:3 cover, then
// one line each in the title's and the author's line heights.
</script>

<template>
  <div class="flex min-w-0 flex-col gap-4" aria-hidden="true">
    <Skeleton class="aspect-2/3 rounded-cover" />
    <div class="flex flex-col gap-0.5">
      <div class="flex h-lh items-center text-label"><Skeleton class="h-4 w-4/5" /></div>
      <div class="flex h-lh items-center text-secondary"><Skeleton class="h-3.5 w-3/5" /></div>
    </div>
  </div>
</template>
