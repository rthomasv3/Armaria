<script setup>
import { computed, nextTick, ref, watch } from 'vue';
import IconChevronRight from '~icons/lucide/chevron-right';
import IconFolder from '~icons/lucide/folder';
import IconFolderUp from '~icons/lucide/folder-up';
import Icon from './Icon.vue';
import Skeleton from './Skeleton.vue';

// A folder on the server and the folders inside it, to tap through (Add library's root
// folder). It only shows; the caller fetches. `open` is emitted with the path to go to
// (a subfolder, or the parent from the Up row). `selected` marks the row of the folder
// that's chosen now (Edit library's current root).
// It fills the height its container gives it (the caller sets one: a fixed height, or the
// space left in a phone's full-screen dialog), never its contents' height, so the dialog
// around it doesn't change size (and jump) while browsing. The folders on screen stay
// until the next listing arrives; the placeholders only show before the first one.
// Keyboard: Up / Down / Home / End move between the rows; when a new listing replaces the
// one that had focus, focus goes to its first row instead of being lost.
const props = defineProps({
  path: { type: String, default: null },
  // null at the top.
  parent: { type: String, default: null },
  folders: { type: Array, default: () => [] }, // [{ name, path }]
  selected: { type: String, default: null },
  loading: { type: Boolean, default: false },
  error: { type: String, default: null },
});

const emit = defineEmits(['open']);

const list = ref(null);
const rows = () => [...(list.value?.querySelectorAll('button') ?? [])];

// A new folder starts at the top of the list, and keeps the keyboard focus in it.
watch(
  () => props.path,
  async () => {
    const hadFocus = Boolean(list.value?.contains(document.activeElement));
    await nextTick();
    if (list.value) {
      list.value.scrollTop = 0;
      if (hadFocus && !list.value.contains(document.activeElement)) {
        rows()[0]?.focus();
      }
    }
  },
  { flush: 'pre' },
);

function onKeydown(event) {
  const all = rows();
  const index = all.indexOf(document.activeElement);
  const moves = { ArrowDown: index + 1, ArrowUp: index - 1, Home: 0, End: all.length - 1 };
  if (index >= 0 && event.key in moves) {
    event.preventDefault();
    all[Math.max(0, Math.min(all.length - 1, moves[event.key]))]?.focus();
  }
}

// The end of a path is what tells folders apart, so a long one keeps its last two parts:
// "…/media/books" (the full path is the tooltip).
const shortPath = computed(() => {
  const parts = (props.path ?? '').split('/').filter(Boolean);
  return parts.length > 2 ? `…/${parts.slice(-2).join('/')}` : (props.path ?? '…');
});

const rowClasses =
  'flex h-control-md w-full shrink-0 items-center gap-3 rounded-control px-3 text-left text-body transition-colors duration-fast ease-standard hover:bg-control-hover';
</script>

<template>
  <div class="flex flex-col overflow-hidden rounded-card bg-control">
    <p class="flex min-w-0 items-center gap-2 border-b border-seam px-4 py-2.5 text-secondary">
      <Icon :icon="IconFolder" />
      <span class="ellipsis" :title="path ?? ''">{{ shortPath }}</span>
    </p>
    <div
      ref="list"
      class="flex min-h-0 flex-1 flex-col overflow-y-auto p-1"
      aria-label="Folders"
      role="group"
      :aria-busy="loading"
      @keydown="onKeydown"
    >
      <template v-if="path === null && loading">
        <div v-for="i in 4" :key="i" class="flex h-control-md shrink-0 items-center gap-3 px-3" aria-hidden="true">
          <Skeleton class="size-5" />
          <Skeleton class="h-4 w-1/2" />
        </div>
      </template>
      <template v-else>
        <button v-if="parent" type="button" :class="rowClasses" @click="emit('open', parent)">
          <Icon :icon="IconFolderUp" class="text-on-frame-muted" />
          <span>Up</span>
        </button>
        <p v-if="error" class="px-3 py-3 text-body text-danger">{{ error }}</p>
        <p v-else-if="folders.length === 0" class="px-3 py-3 text-body text-on-frame-muted">No folders inside.</p>
        <button
          v-for="folder in error ? [] : folders"
          :key="folder.path"
          type="button"
          :class="[rowClasses, folder.path === selected ? 'font-semibold text-accent' : '']"
          :aria-current="folder.path === selected ? 'true' : undefined"
          @click="emit('open', folder.path)"
        >
          <Icon :icon="IconFolder" :class="folder.path === selected ? '' : 'text-on-frame-muted'" />
          <span class="ellipsis flex-1">{{ folder.name }}</span>
          <span v-if="folder.path === selected" class="text-secondary">Current</span>
          <Icon :icon="IconChevronRight" class="text-on-frame-muted" />
        </button>
      </template>
    </div>
  </div>
</template>
