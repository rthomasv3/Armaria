<script setup>
import { ref, watch } from 'vue';
import Button from './Button.vue';
import Skeleton from './Skeleton.vue';
import TextButton from './TextButton.vue';

// A word's definitions (the reader's dictionary), as the dictionary endpoint gives them
// (api/dictionary.js): a section
// per headword (the selected word first when it's one, then its base forms; one that isn't
// the word says "from running"), its parts of speech, then numbered senses, the most common
// first, each with its examples in muted italic. The first 3 senses of each part of
// speech show, then "5 more" shows the rest in place. `status`: loading (placeholders),
// ready, or failed (Try again: `retry`). Nothing found: "No definition for “Netherfield”".
const props = defineProps({
  // The selection, shown until the result says how it was looked up.
  word: { type: String, required: true },
  // { word, entries: [{ headword, groups: [{ partOfSpeech, senses: [{ definition, examples }] }] }] }
  result: { type: Object, default: null },
  status: { type: String, default: 'ready' },
});
defineEmits(['retry']);

const firstSenses = 3;
const expanded = ref(new Set());
watch(
  () => props.result,
  () => (expanded.value = new Set()),
);

const groupKey = (entry, group) => `${entry.headword}|${group.partOfSpeech}`;
const senses = (entry, group) => (expanded.value.has(groupKey(entry, group)) ? group.senses : group.senses.slice(0, firstSenses));
const hidden = (entry, group) => group.senses.length - senses(entry, group).length;
const isFrom = (entry) => entry.headword.toLowerCase() !== props.result.word.toLowerCase();
const capitalized = (text) => text.charAt(0).toUpperCase() + text.slice(1);

function expand(entry, group) {
  expanded.value = new Set([...expanded.value, groupKey(entry, group)]);
}
</script>

<template>
  <div class="flex flex-col px-4 pt-1 pb-5">
    <div v-if="status === 'loading'" class="flex flex-col gap-3 pt-1" aria-busy="true">
      <Skeleton class="h-6 w-36" />
      <Skeleton class="h-4 w-16" />
      <Skeleton class="h-4 w-full" />
      <Skeleton class="h-4 w-4/5" />
    </div>
    <div v-else-if="status === 'failed'" class="flex flex-col items-start gap-3">
      <p class="text-body">Couldn’t look up “{{ word }}”</p>
      <Button @click="$emit('retry')">Try again</Button>
    </div>
    <p v-else-if="!result?.entries.length" class="text-body">No definition for “{{ word }}”</p>
    <template v-else>
      <section v-for="(entry, i) in result.entries" :key="entry.headword" :class="i > 0 ? 'mt-6' : ''">
        <h2 class="flex flex-wrap items-baseline gap-x-2 text-subheading">
          <span>{{ entry.headword }}</span>
          <span v-if="isFrom(entry)" class="text-secondary">from <i>{{ result.word }}</i></span>
        </h2>
        <template v-for="group in entry.groups" :key="group.partOfSpeech">
          <h3 class="mt-3 text-secondary font-semibold">{{ capitalized(group.partOfSpeech) }}</h3>
          <ol class="list-decimal pl-6 marker:text-on-surface-muted">
            <li v-for="(sense, n) in senses(entry, group)" :key="n" class="py-1 text-body">
              {{ sense.definition }}
              <span v-if="sense.examples.length" class="mt-0.5 block text-secondary italic">{{ sense.examples.join(' · ') }}</span>
            </li>
          </ol>
          <p v-if="hidden(entry, group) > 0" class="pt-1 pl-6 text-secondary">
            <TextButton @click="expand(entry, group)">{{ hidden(entry, group) }} more</TextButton>
          </p>
        </template>
      </section>
    </template>
  </div>
</template>
