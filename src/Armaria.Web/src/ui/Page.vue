<script setup>
// A page's outer padding and the gap between its blocks (header, sections). Pages
// put PageHeader and Sections inside; spacing comes from here, never from margins.
// It spans the whole content area at every width, so what a page puts at its right edge
// (a count, a toolbar, a row's arrows) lines up with the header's tools above. Width
// limits belong to content, not pages: text and lists of rows keep a reading width
// (max-w-152: the book page's text, Settings' tabs, Notice's text); cover grids and rows fill.
</script>

<template>
  <div class="flex w-full flex-col gap-6 px-4 pt-5 pb-12 md:gap-8 md:px-10 md:pt-8 md:pb-20">
    <slot />
  </div>
</template>
