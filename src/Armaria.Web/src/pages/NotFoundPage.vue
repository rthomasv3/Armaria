<script setup>
import IconMapPinOff from '~icons/lucide/map-pin-off';
import Button from '@/ui/Button.vue';
import EmptyState from '@/ui/EmptyState.vue';
import Page from '@/ui/Page.vue';
</script>

<template>
  <Page>
    <EmptyState :icon="IconMapPinOff" title="There’s no page here" message="The link may be old, or mistyped.">
      <template #action>
        <Button to="/" variant="primary">Go home</Button>
      </template>
    </EmptyState>
  </Page>
</template>
