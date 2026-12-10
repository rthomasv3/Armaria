<script setup>
import { ToastClose, ToastDescription, ToastProvider, ToastRoot, ToastViewport } from 'reka-ui';
import IconX from '~icons/lucide/x';
import Icon from './Icon.vue';
import { dismissToast, toasts } from './toast.js';

// Shows the toasts from toast.js. Each closes by itself after 5 s (paused while hovered
// or focused), with its close button, or with a swipe; screen readers announce them.
// Bottom right on wide screens; bottom centre on phones, above the bottom bar.
</script>

<template>
  <ToastProvider :duration="5000" swipe-direction="right" label="Notifications">
    <ToastRoot
      v-for="item in toasts"
      :key="item.id"
      :default-open="true"
      class="toast flex w-full items-center gap-3 rounded-card bg-tooltip py-3 pr-2 pl-4 text-body text-on-tooltip shadow-lg"
      @update:open="(open) => !open && dismissToast(item.id)"
    >
      <ToastDescription class="min-w-0 flex-1">{{ item.message }}</ToastDescription>
      <RouterLink v-if="item.to" :to="item.to" class="shrink-0 rounded-control px-2 text-label underline" @click="dismissToast(item.id)">
        {{ item.label }}
      </RouterLink>
      <ToastClose class="-my-1.5 grid size-control-md shrink-0 place-items-center rounded-control opacity-70 hover:opacity-100" aria-label="Dismiss">
        <Icon :icon="IconX" />
      </ToastClose>
    </ToastRoot>
    <ToastViewport
      class="fixed inset-x-4 bottom-[calc(5rem+env(safe-area-inset-bottom))] z-[60] flex flex-col items-center gap-2 outline-none md:inset-x-auto md:right-6 md:bottom-6 md:w-96 md:items-end"
    />
  </ToastProvider>
</template>

<style scoped>
/* Slides in from the edge it's swiped away to; reduced motion turns durations to zero. */
.toast[data-state="open"] {
  animation: toast-in var(--duration-base) var(--ease-standard);
}

.toast[data-swipe="move"] {
  transform: translateX(var(--reka-toast-swipe-move-x));
}

.toast[data-swipe="end"] {
  animation: toast-out var(--duration-base) var(--ease-standard) forwards;
}

@keyframes toast-in {
  from {
    opacity: 0;
    transform: translateY(0.5rem);
  }
}

@keyframes toast-out {
  to {
    opacity: 0;
    transform: translateX(100%);
  }
}
</style>
