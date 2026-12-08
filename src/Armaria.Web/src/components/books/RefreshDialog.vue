<script setup>
import { computed, ref, watch } from 'vue';
import { refresh } from '@/api/books.js';
import { useDialogBook } from '@/composables/useDialogBook.js';
import { useBookActionsStore } from '@/stores/bookActions.js';
import Dialog from '@/ui/Dialog.vue';
import ErrorState from '@/ui/ErrorState.vue';
import Field from '@/ui/Field.vue';
import LoadingState from '@/ui/LoadingState.vue';
import Select from '@/ui/Select.vue';
import Switch from '@/ui/Switch.vue';
import { canRefresh } from './editing.js';

// Refresh metadata: fetch the edition's Open Library record again (the one Identify
// matched, or its ISBN's). It overwrites manual edits to the fields it replaces, so it
// asks first. With nothing to refresh from (no ISBN, never identified: only reachable
// from a card's menu), it says so and offers Identify instead.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  bookId: { type: [String, Number], required: true },
  editionId: { type: [String, Number], default: null },
});

const emit = defineEmits(['saved']);

const actions = useBookActionsStore();
const { book, loading, error, reload, editionId, edition, options } = useDialogBook(
  () => open.value,
  () => props.bookId,
  () => props.editionId,
);

const replaceCover = ref(false);
const busy = ref(false);
const dialogError = ref(null);

watch(edition, (value) => {
  replaceCover.value = Boolean(value) && !value.coverUrl;
  dialogError.value = null;
});

const possible = computed(() => canRefresh(edition.value));

async function run() {
  if (!possible.value) {
    actions.open('identify', props.bookId, editionId.value);
    return;
  }
  busy.value = true;
  dialogError.value = null;
  try {
    emit('saved', await refresh(props.bookId, Number(editionId.value), replaceCover.value));
    open.value = false;
  } catch (e) {
    dialogError.value = e.message;
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <Dialog
    v-model:open="open"
    title="Refresh metadata"
    :action="book && !possible ? 'Identify' : 'Refresh'"
    :action-disabled="!book"
    :busy="busy"
    :error="dialogError"
    @action="run"
  >
    <LoadingState v-if="loading" kind="lines" :count="3" />
    <ErrorState v-else-if="error" title="Couldn’t load this book" :error="error" :message="error.message" @retry="reload" />
    <div v-else-if="book" class="flex flex-col gap-6">
      <Field v-if="options.length > 1" label="Edition">
        <Select v-model="editionId" :options="options" />
      </Field>
      <template v-if="possible">
        <p class="text-body">
          This fetches the edition’s Open Library record again. The title, subtitle, description, genres, publisher, year, page count
          and ISBN are replaced wherever Open Library has them, including changes made by hand. Authors, series and tags are only
          filled in when they’re empty.
        </p>
        <Switch v-model="replaceCover" label="Replace cover" hint="Use Open Library’s cover for this edition." />
      </template>
      <p v-else class="text-body">
        This edition has no ISBN and hasn’t been identified, so there’s nothing to refresh from. Identify finds it on Open Library
        first.
      </p>
    </div>
  </Dialog>
</template>
