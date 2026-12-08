<script setup>
import SettingsNav from '@/components/settings/SettingsNav.vue';

// /settings below 64rem (phones, tablets): the tabs as a list of rows to tap into
// (wider screens open Account instead).
</script>

<template>
  <div class="lg:hidden">
    <SettingsNav drill />
  </div>
</template>
