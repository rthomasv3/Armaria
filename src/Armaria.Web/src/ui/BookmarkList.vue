<script setup>
import { computed, nextTick, onMounted, ref, watch } from 'vue';
import IconX from '~icons/lucide/x';
import Icon from './Icon.vue';

// A book's bookmarks (the reader's Bookmarks tab): laid out like MatchList, grouped under
// the chapter each is in, in book order;
// each the text its page starts with (one or two lines) and at the right its print page or
// percentage. The ones on the page in view are marked like Contents' current entry, and the
// list opens scrolled to them. Above, the count and Edit: while editing (`v-model:editing`)
// a round × takes each row's page column, its edge in line with the pages and Done, and a
// row no longer jumps. ↑ ↓ move between rows, Enter chooses (`choose`), Delete or Backspace
// removes the focused one (`remove`), editing or not. Empty: "No bookmarks yet".
const editing = defineModel('editing', { type: Boolean, default: false });

const props = defineProps({
  // [{ id, text, label, heading, headingId }] in book order: `text` the snippet (or "Page 12"
  // when the page had none), `label` the page or percentage at the right, or null.
  entries: { type: Array, required: true },
  // The ids of those in view.
  currentIds: { type: Array, default: () => [] },
});
const emit = defineEmits(['choose', 'remove']);

const list = ref(null);

const count = computed(() => (props.entries.length === 1 ? '1 bookmark' : `${props.entries.length.toLocaleString()} bookmarks`));
const isCurrent = (entry) => props.currentIds.includes(entry.id);
const firstCurrent = computed(() => props.entries.find(isCurrent)?.id ?? null);
// A heading where the chapter changes.
const startsGroup = (i) => i === 0 || props.entries[i - 1].headingId !== props.entries[i].headingId;

watch(
  () => props.entries.length,
  (length) => {
    if (!length) {
      editing.value = false;
    }
  },
);

onMounted(async () => {
  await nextTick();
  list.value?.querySelector('[aria-current]')?.scrollIntoView({ block: 'center' });
});

const rowButtons = () => [...(list.value?.querySelectorAll('[data-row]') ?? [])];

async function onKey(event) {
  const buttons = rowButtons();
  const at = buttons.indexOf(document.activeElement);
  if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
    event.preventDefault();
    const next = buttons[Math.min(buttons.length - 1, Math.max(0, at + (event.key === 'ArrowDown' ? 1 : -1)))];
    next?.focus();
    next?.scrollIntoView({ block: 'nearest' });
  } else if ((event.key === 'Delete' || event.key === 'Backspace') && at >= 0) {
    event.preventDefault();
    emit('remove', props.entries[at]);
    // The focus goes to the row that takes its place (the one before, if it was the last).
    await nextTick();
    const left = rowButtons();
    left[Math.min(at, left.length - 1)]?.focus();
  }
}
</script>

<template>
  <div v-if="entries.length" class="flex flex-col pb-4">
    <div class="flex items-center gap-2 pt-1 pr-1 pl-4">
      <p class="min-w-0 flex-1 text-secondary">{{ count }}</p>
      <button
        type="button"
        class="h-control-md rounded-control px-3 text-body transition-colors duration-fast ease-standard hover:bg-control"
        :class="editing ? 'font-semibold text-accent' : 'text-on-surface'"
        @click="editing = !editing"
      >
        {{ editing ? 'Done' : 'Edit' }}
      </button>
    </div>
    <ol ref="list" aria-label="Bookmarks" @keydown="onKey">
      <li v-for="(entry, i) in entries" :key="entry.id">
        <p v-if="startsGroup(i) && entry.heading" class="px-4 pt-4 pb-1 text-secondary font-semibold">{{ entry.heading }}</p>
        <div
          v-if="editing"
          class="flex min-h-11 items-baseline gap-4 py-2.5 pr-4 pl-4 text-body"
          :class="isCurrent(entry) ? 'text-accent shadow-[inset_0.1875rem_0_0_var(--color-accent)]' : ''"
        >
          <span class="line-clamp-2 min-w-0 flex-1">{{ entry.text }}</span>
          <button
            data-row
            type="button"
            class="-mr-[calc((var(--spacing-control-md)-1.75rem)/2)] -my-[calc((var(--spacing-control-md)-1.75rem)/2)] grid size-control-md shrink-0 place-items-center self-center rounded-full text-on-surface focus-visible:outline-none [&:focus-visible>span]:outline-2 [&:focus-visible>span]:outline-accent"
            :aria-label="`Remove bookmark: ${entry.text}`"
            @click="emit('remove', entry)"
          >
            <span class="grid size-7 place-items-center rounded-full bg-control transition-colors duration-fast ease-standard hover:bg-control-hover">
              <Icon :icon="IconX" class="size-3.5" />
            </span>
          </button>
        </div>
        <button
          v-else
          data-row
          type="button"
          class="flex min-h-11 w-full items-baseline gap-4 py-2.5 pr-4 pl-4 text-left text-body transition-colors duration-fast ease-standard hover:bg-control focus-visible:bg-control focus-visible:outline-none"
          :class="isCurrent(entry) ? 'text-accent shadow-[inset_0.1875rem_0_0_var(--color-accent)]' : ''"
          :aria-current="isCurrent(entry) ? 'location' : undefined"
          :data-autofocus="entry.id === firstCurrent ? '' : undefined"
          @click="emit('choose', entry)"
        >
          <span class="line-clamp-2 min-w-0 flex-1">{{ entry.text }}</span>
          <span v-if="entry.label" class="text-secondary">{{ entry.label }}</span>
        </button>
      </li>
    </ol>
  </div>
  <div v-else class="flex flex-col items-center gap-1 px-4 py-6 text-center">
    <p class="text-label">No bookmarks yet</p>
    <p class="text-secondary">Bookmark a page to find it here.</p>
  </div>
</template>
