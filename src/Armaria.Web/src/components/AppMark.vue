<script setup>
// The app's mark and, unless `markOnly`, its name. Used in the sidebar, the phone
// header and the signed-out screens. The mark is the app icon itself (public/icon.svg,
// built by icon/render.sh), so the tab, the header and the home screen all match.
defineProps({
  markOnly: { type: Boolean, default: false },
});
</script>

<template>
  <span class="flex items-center gap-2.5">
    <img src="/icon.svg" alt="" class="size-7 shrink-0" />
    <span v-if="!markOnly" class="text-label">Armaria</span>
  </span>
</template>
