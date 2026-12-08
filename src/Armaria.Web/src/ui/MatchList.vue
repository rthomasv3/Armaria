<script setup>
import { nextTick, onMounted, ref } from 'vue';
import Highlight from './Highlight.vue';

// Search results in a book (the reader's search panel): each
// match with its context, one or two lines, the match in the accent color and weight,
// grouped under the chapter it's in, with its print page at the right when there is one.
// The current one (the result jumped to) is marked like Contents' current entry; the list
// opens scrolled to it, and it takes the focus in a SidePanel unless `focusCurrent` is off. ↑ ↓ move between results and Enter (a click) chooses one; ↑ from the
// first goes back to the field (`leave`).
const props = defineProps({
  // [{ id, heading, headingId, page, excerpt: { pre, match, post } }] in book order.
  results: { type: Array, required: true },
  currentId: { type: Number, default: null },
  focusCurrent: { type: Boolean, default: true },
});
const emit = defineEmits(['choose', 'leave']);

const list = ref(null);

onMounted(async () => {
  await nextTick();
  list.value?.querySelector('[aria-current]')?.scrollIntoView({ block: 'center' });
});

// A heading where the chapter changes.
const startsGroup = (i) => i === 0 || props.results[i - 1].headingId !== props.results[i].headingId;

function onKey(event) {
  if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') {
    return;
  }
  event.preventDefault();
  const buttons = [...list.value.querySelectorAll('button')];
  const at = buttons.indexOf(document.activeElement);
  if (at <= 0 && event.key === 'ArrowUp') {
    emit('leave');
    return;
  }
  const next = buttons[Math.min(buttons.length - 1, at + (event.key === 'ArrowDown' ? 1 : -1))];
  next?.focus();
  next?.scrollIntoView({ block: 'nearest' });
}

// From the field: into the list, at the current result or the first.
function focus() {
  const button = list.value?.querySelector('[aria-current]') ?? list.value?.querySelector('button');
  button?.focus();
  button?.scrollIntoView({ block: 'nearest' });
}

defineExpose({ focus });
</script>

<template>
  <ol ref="list" class="flex flex-col pb-4" aria-label="Results" @keydown="onKey">
    <li v-for="(result, i) in results" :key="result.id">
      <p v-if="startsGroup(i) && result.heading" class="px-4 pt-4 pb-1 text-secondary font-semibold">{{ result.heading }}</p>
      <button
        type="button"
        class="flex min-h-11 w-full items-baseline gap-4 py-2.5 pr-4 pl-4 text-left text-body transition-colors duration-fast ease-standard hover:bg-control focus-visible:bg-control focus-visible:outline-none"
        :class="result.id === currentId ? 'shadow-[inset_0.1875rem_0_0_var(--color-accent)]' : ''"
        :aria-current="result.id === currentId ? 'location' : undefined"
        :data-autofocus="focusCurrent && result.id === currentId ? '' : undefined"
        @click="emit('choose', result)"
      >
        <Highlight
          class="line-clamp-2 min-w-0 flex-1"
          :text="result.excerpt.pre + result.excerpt.match + result.excerpt.post"
          :start="result.excerpt.pre.length"
          :length="result.excerpt.match.length"
        />
        <span v-if="result.page" class="text-secondary">p. {{ result.page }}</span>
      </button>
    </li>
  </ol>
</template>
