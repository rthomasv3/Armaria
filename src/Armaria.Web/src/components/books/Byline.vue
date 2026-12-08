<script setup>
import { computed } from 'vue';
import TextLink from '@/ui/TextLink.vue';

// "by Ann, Bea and Cy", each name linking to their author page. With `limit`, the rest
// collapse into "and 17 others" (a series' authors come most-books first). Takes its
// type from where it sits (a subtitle, a line under a title).
const props = defineProps({
  people: { type: Array, required: true }, // [{ id, name }]
  limit: { type: Number, default: null },
});

const shown = computed(() => (props.limit && props.people.length > props.limit + 1 ? props.people.slice(0, props.limit) : props.people));
const others = computed(() => props.people.length - shown.value.length);

function joiner(i) {
  const last = i === shown.value.length - 1 && others.value === 0;
  return last ? ' and ' : ', ';
}
</script>

<template>
  <span>
    by
    <template v-for="(person, i) in shown" :key="person.id">
      <template v-if="i > 0">{{ joiner(i) }}</template>
      <TextLink :to="`/authors/${person.id}`">{{ person.name }}</TextLink>
    </template>
    <template v-if="others > 0"> and {{ others }} others</template>
  </span>
</template>
