<script setup>
import { SwitchRoot, SwitchThumb } from 'reka-ui';
import IconMoon from '~icons/lucide/moon';
import IconSun from '~icons/lucide/sun';
import { useThemeStore } from '@/stores/theme.js';
import Icon from './Icon.vue';

// The header's sun/moon switch: off is light, on is dark. Built from the same colors
// as the other controls on the frame: the track is the sidebar's selected fill, a
// raised thumb sits under the current mode's icon, and the other icon stays visible
// in the muted control color.
const theme = useThemeStore();
</script>

<template>
  <SwitchRoot
    :model-value="theme.isDark"
    aria-label="Dark mode"
    class="relative h-8 w-15 shrink-0 rounded-full bg-nav-active before:absolute before:inset-x-0 before:-inset-y-1.5"
    @update:model-value="theme.setDark"
  >
    <SwitchThumb
      class="absolute top-0.5 left-0.5 size-7 rounded-full bg-raised shadow-sm transition-transform duration-base ease-standard data-[state=checked]:translate-x-7"
    />
    <span class="absolute inset-0.5 grid grid-cols-2" aria-hidden="true">
      <span class="grid place-items-center" :class="theme.isDark ? 'text-on-frame-muted' : 'text-on-surface'">
        <Icon :icon="IconSun" class="size-4" />
      </span>
      <span class="grid place-items-center" :class="theme.isDark ? 'text-on-surface' : 'text-on-frame-muted'">
        <Icon :icon="IconMoon" class="size-4" />
      </span>
    </span>
  </SwitchRoot>
</template>
