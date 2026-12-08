<script setup>
// The downloads still in progress or waiting (DownloadRows in the default slot), in queue
// order: one column on phones, and from 48rem as many columns as fit, each at least 20rem,
// so the queue fills the page the way the covers under it
// do and no row's bar runs the width of a wide screen.
</script>

<template>
  <ul class="grid grid-cols-1 gap-x-10 md:grid-cols-[repeat(auto-fill,minmax(20rem,1fr))]">
    <slot />
  </ul>
</template>
