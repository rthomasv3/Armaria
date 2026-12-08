<script setup>
import { ref, shallowRef, watch } from 'vue';
import IconSearch from '~icons/lucide/search';
import IconSearchX from '~icons/lucide/search-x';
import { identify, searchCandidates } from '@/api/books.js';
import { useDialogBook } from '@/composables/useDialogBook.js';
import Button from '@/ui/Button.vue';
import ChoiceGroup from '@/ui/ChoiceGroup.vue';
import Dialog from '@/ui/Dialog.vue';
import EmptyState from '@/ui/EmptyState.vue';
import ErrorState from '@/ui/ErrorState.vue';
import Field from '@/ui/Field.vue';
import LoadingState from '@/ui/LoadingState.vue';
import ResultChoice from '@/ui/ResultChoice.vue';
import Select from '@/ui/Select.vue';
import Switch from '@/ui/Switch.vue';
import TextInput from '@/ui/TextInput.vue';

// Identify: find the book on Open Library and apply a match to one edition. The search
// starts filled from the book (title, first author, the edition's ISBN) and runs once on
// open; after that only on Enter or Search, since each one is a request to Open Library.
// Picking a result selects it; Save applies it. "Replace cover" starts on only when the
// edition has no cover: a cover from the file is usually the better one.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  bookId: { type: [String, Number], required: true },
  editionId: { type: [String, Number], default: null },
});

const emit = defineEmits(['saved']);

const { book, loading, error, reload, editionId, edition, options } = useDialogBook(
  () => open.value,
  () => props.bookId,
  () => props.editionId,
);

const title = ref('');
const author = ref('');
const isbn = ref('');
const replaceCover = ref(false);
const candidates = shallowRef(null);
const searching = ref(false);
const searchError = ref(null);
const picked = ref(null);
const busy = ref(false);
const dialogError = ref(null);
let latest = 0;

// Filled again (and searched) whenever the dialog loads or the edition changes.
watch([book, editionId], ([b]) => {
  if (b && edition.value) {
    title.value = b.title;
    author.value = b.contributors.find((c) => c.role === 'aut')?.name ?? '';
    isbn.value = edition.value.isbn ?? '';
    replaceCover.value = !edition.value.coverUrl;
    search();
  }
});

async function search() {
  const query = { title: title.value.trim(), author: author.value.trim(), isbn: isbn.value.trim() };
  const request = ++latest;
  picked.value = null;
  dialogError.value = null;
  searchError.value = null;
  if (!query.isbn && !query.title) {
    candidates.value = null;
    searchError.value = { message: 'Enter a title or an ISBN to search for.' };
    return;
  }
  searching.value = true;
  try {
    const result = await searchCandidates(props.bookId, query);
    if (request === latest) {
      candidates.value = result.candidates;
    }
  } catch (e) {
    if (request === latest) {
      candidates.value = null;
      searchError.value = e;
    }
  } finally {
    if (request === latest) {
      searching.value = false;
    }
  }
}

function details(candidate) {
  return [candidate.authors.join(', '), [candidate.publishedYear, candidate.publisher].filter(Boolean).join(', ')].filter(Boolean);
}

async function save() {
  busy.value = true;
  dialogError.value = null;
  try {
    emit('saved', await identify(props.bookId, Number(editionId.value), picked.value, replaceCover.value));
    open.value = false;
  } catch (e) {
    dialogError.value = e.message;
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <Dialog v-model:open="open" title="Identify" :busy="busy" :action-disabled="!picked" :error="dialogError" @action="save">
    <LoadingState v-if="loading" kind="lines" />
    <ErrorState v-else-if="error" title="Couldn’t load this book" :error="error" :message="error.message" @retry="reload" />
    <div v-else-if="book" class="flex flex-col gap-8">
      <form class="flex flex-col gap-6" @submit.prevent="search">
        <Field v-if="options.length > 1" label="Edition">
          <Select v-model="editionId" :options="options" />
        </Field>
        <Field label="Title">
          <TextInput v-model="title" maxlength="500" enterkeyhint="search" />
        </Field>
        <Field label="Author">
          <TextInput v-model="author" maxlength="200" enterkeyhint="search" />
        </Field>
        <Field label="ISBN" hint="When there’s an ISBN, only it is searched.">
          <TextInput v-model="isbn" maxlength="20" enterkeyhint="search" />
        </Field>
        <div>
          <Button type="submit" :icon="IconSearch" :loading="searching">Search</Button>
        </div>
      </form>

      <section aria-label="Matches" aria-live="polite">
        <LoadingState v-if="searching && !candidates" kind="lines" :count="4" />
        <ErrorState v-else-if="searchError" title="Couldn’t search" :error="searchError" :message="searchError.message" :retrying="searching" @retry="search" />
        <EmptyState
          v-else-if="candidates && candidates.length === 0"
          :icon="IconSearchX"
          title="No matches on Open Library"
:message="isbn.trim() ? 'Clear the ISBN to search by title and author instead.' : 'Try a shorter title, or check the author’s name.'"
        />
        <ChoiceGroup v-else-if="candidates" v-model="picked" label="Matches" class="flex flex-col gap-1">
          <ResultChoice
            v-for="candidate in candidates"
            :key="candidate.editionKey"
            :value="candidate.editionKey"
            :title="candidate.title"
            :subtitle="candidate.subtitle"
            :details="details(candidate)"
            :cover="candidate.coverPreviewUrl ? { src: candidate.coverPreviewUrl } : null"
          />
        </ChoiceGroup>
      </section>

      <!-- Below the matches, beside Save it belongs to, so the results aren't pushed down. -->
      <Switch v-model="replaceCover" label="Replace cover" hint="Use Open Library’s cover for this edition." />
    </div>
  </Dialog>
</template>
