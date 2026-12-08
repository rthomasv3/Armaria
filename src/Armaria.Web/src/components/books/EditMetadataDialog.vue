<script setup>
import { computed, reactive, ref, shallowRef, watch } from 'vue';
import IconHash from '~icons/lucide/hash';
import { updateBook, updateEdition } from '@/api/books.js';
import { directionNames } from '@/api/comics.js';
import { getLibraryFacets } from '@/api/libraries.js';
import { useDialogBook } from '@/composables/useDialogBook.js';
import ChipInput from '@/ui/ChipInput.vue';
import Dialog from '@/ui/Dialog.vue';
import ErrorState from '@/ui/ErrorState.vue';
import Field from '@/ui/Field.vue';
import LoadingState from '@/ui/LoadingState.vue';
import RowList from '@/ui/RowList.vue';
import Section from '@/ui/Section.vue';
import Select from '@/ui/Select.vue';
import TextArea from '@/ui/TextArea.vue';
import { focusFirstInvalid } from '@/ui/field.js';
import TextInput from '@/ui/TextInput.vue';
import { roleNames, roleOptions } from './editing.js';

// Edit metadata: the book's own fields ("Book", shared by every edition) and one
// edition's ("This edition", picked with the Edition select when there's more than one).
// Only what changed is sent, the book first and then each changed edition; what's typed
// for each edition is kept while switching. If an edition fails after the book saved,
// the dialog stays open on that edition with the error, and Save sends only what's left.
// Every successful save is passed on (`saved`), so the page shows it even if the user
// then cancels.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  bookId: { type: [String, Number], required: true },
  editionId: { type: [String, Number], default: null },
});

const emit = defineEmits(['saved']);

const { book, loading, error, reload, editionId, options } = useDialogBook(
  () => open.value,
  () => props.bookId,
  () => props.editionId,
);

// The input limits match the server's, so most problems are stopped while typing.
const maxTitle = 500;
const maxName = 200;
const maxDescription = 100_000;
const maxLanguage = 35;

const form = ref(null);
const editions = reactive({});
// What was last loaded or saved, to tell what changed.
let savedBook = '';
const savedEditions = {};
let savedTitle = '';
let savedSortTitle = '';
const sortTitleTouched = ref(false);
const suggestions = shallowRef({ genres: [], tags: [] });
const busy = ref(false);
const errors = reactive({});
const dialogError = ref(null);

function bookForm(b) {
  return {
    title: b.title,
    sortTitle: b.sortTitle ?? '',
    subtitle: b.subtitle ?? '',
    description: b.description ?? '',
    contributors: b.contributors.map((c) => ({ name: c.name, role: c.role })),
    series: b.series.map((s) => ({ name: s.name, position: s.position === null ? '' : String(s.position) })),
    genres: [...b.genres],
    tags: [...b.tags],
    // Comics: the numbers (both empty: a Special) and the book's own reading direction.
    comic: b.comic
      ? {
          volume: b.comic.volumeNumber === null ? '' : String(b.comic.volumeNumber),
          chapter: b.comic.chapterNumber === null ? '' : String(b.comic.chapterNumber),
          direction: b.comic.readingDirection ?? 'unset',
        }
      : null,
  };
}

const directionOptions = [
  { value: 'unset', label: 'Not set' },
  ...Object.entries(directionNames).map(([value, label]) => ({ value, label })),
];
// "Issue" for a series of issues (#12), else "Volume".
const volumeLabel = computed(() => (book.value?.comic?.volumeKind === 'issue' ? 'Issue' : 'Volume'));

function editionForm(e) {
  return {
    publisher: e.publisher ?? '',
    publishedYear: e.publishedYear === null ? '' : String(e.publishedYear),
    isbn: e.isbn ?? '',
    language: e.language ?? '',
    pageCount: e.pageCount === null ? '' : String(e.pageCount),
  };
}

function start(b) {
  form.value = bookForm(b);
  savedBook = JSON.stringify(form.value);
  savedTitle = b.title;
  savedSortTitle = b.sortTitle ?? '';
  sortTitleTouched.value = false;
  for (const key of Object.keys(editions)) {
    delete editions[key];
  }
  for (const e of b.editions) {
    editions[e.id] = editionForm(e);
    savedEditions[e.id] = JSON.stringify(editions[e.id]);
  }
  loadSuggestions(b.libraryId);
}

async function loadSuggestions(libraryId) {
  try {
    const facets = await getLibraryFacets(libraryId);
    suggestions.value = { genres: facets.genres.map((g) => g.name), tags: facets.tags.map((t) => t.name) };
  } catch {
    // Suggestions are a help, not a need: the fields work without them.
    suggestions.value = { genres: [], tags: [] };
  }
}

watch(open, (value) => {
  if (value) {
    form.value = null;
    dialogError.value = null;
    clearErrors();
  }
});

watch(book, (b) => {
  if (b && !form.value) {
    start(b);
  }
});

const edition = computed(() => (editionId.value ? editions[editionId.value] : null));

// A role a file brought in that isn't in the curated list still shows in its row.
function rolesFor(role) {
  return roleOptions.some((o) => o.value === role) ? roleOptions : [...roleOptions, { value: role, label: roleNames[role] ?? role }];
}

const bookChanged = computed(() => form.value !== null && JSON.stringify(form.value) !== savedBook);
const changedEditions = computed(() => Object.keys(editions).filter((id) => JSON.stringify(editions[id]) !== savedEditions[id]));
const changed = computed(() => bookChanged.value || changedEditions.value.length > 0);

function clearErrors() {
  for (const key of Object.keys(errors)) {
    delete errors[key];
  }
}

const text = (value) => value.trim() || null;

// "2.5" or "2,5"; null when empty, NaN when it isn't a number.
function number(value) {
  const clean = value.trim().replace(',', '.');
  return clean === '' ? null : /^\d+(\.\d+)?$/.test(clean) ? Number(clean) : NaN;
}

function bookPayload() {
  const f = form.value;
  const title = f.title.trim();
  // Left alone, the sort title follows a changed title (the server works it out).
  let sortTitle = f.sortTitle.trim();
  if (!sortTitleTouched.value && title !== savedTitle && sortTitle === savedSortTitle) {
    sortTitle = '';
  }
  return {
    title,
    sortTitle,
    subtitle: text(f.subtitle),
    description: text(f.description),
    contributors: f.contributors.filter((c) => c.name.trim()).map((c) => ({ name: c.name.trim(), role: c.role })),
    series: f.series.filter((s) => s.name.trim()).map((s) => ({ name: s.name.trim(), position: number(s.position) })),
    genres: f.genres,
    tags: f.tags,
    comic: f.comic
      ? { volumeNumber: number(f.comic.volume), chapterNumber: number(f.comic.chapter), readingDirection: f.comic.direction === 'unset' ? null : f.comic.direction }
      : null,
  };
}

function editionPayload(e) {
  return {
    publisher: text(e.publisher),
    publishedYear: number(e.publishedYear),
    isbn: text(e.isbn),
    language: text(e.language),
    pageCount: number(e.pageCount),
  };
}

// Text that can't become a number can't be sent at all, so it's caught here; every
// other rule is the server's.
function checkNumbers() {
  const bad = form.value.series.some((s) => s.name.trim() && Number.isNaN(number(s.position)));
  if (bad) {
    errors.series = 'A series position is a number, like 1 or 2.5.';
  }
  const c = form.value.comic;
  const badComic = c !== null && (Number.isNaN(number(c.volume)) || Number.isNaN(number(c.chapter)));
  if (badComic) {
    errors.comicNumbers = 'Numbers are like 3 or 10.5.';
  }
  for (const id of changedEditions.value) {
    const e = editions[id];
    const year = Number.isInteger(number(e.publishedYear)) || e.publishedYear.trim() === '';
    const pages = Number.isInteger(number(e.pageCount)) || e.pageCount.trim() === '';
    if (!year || !pages) {
      editionId.value = id;
      if (!year) {
        errors.publishedYear = 'Enter a year, like 1902.';
      }
      if (!pages) {
        errors.pageCount = 'Enter a whole number of pages.';
      }
      return false;
    }
  }
  return !bad && !badComic;
}

const fieldFor = {
  'invalid-title': 'title',
  'invalid-isbn': 'isbn',
  'invalid-year': 'publishedYear',
  'invalid-page-count': 'pageCount',
  'invalid-position': 'series',
  'invalid-number': 'comicNumbers',
};

function show(e) {
  const field = fieldFor[e.code];
  if (field) {
    errors[field] = e.message;
    focusFirstInvalid();
  } else {
    dialogError.value = e.message;
  }
}

async function save() {
  clearErrors();
  dialogError.value = null;
  if (!checkNumbers()) {
    focusFirstInvalid();
    return;
  }
  busy.value = true;
  try {
    if (bookChanged.value) {
      const result = await updateBook(props.bookId, bookPayload());
      savedTitle = result.title;
      savedSortTitle = result.sortTitle ?? '';
      form.value.sortTitle = savedSortTitle;
      savedBook = JSON.stringify(form.value);
      sortTitleTouched.value = false;
      emit('saved', result);
    }
    for (const id of changedEditions.value) {
      try {
        const result = await updateEdition(props.bookId, id, editionPayload(editions[id]));
        savedEditions[id] = JSON.stringify(editions[id]);
        emit('saved', result);
      } catch (e) {
        editionId.value = id;
        throw e;
      }
    }
    open.value = false;
  } catch (e) {
    show(e);
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <Dialog v-model:open="open" title="Edit metadata" :busy="busy" :action-disabled="!changed" :error="dialogError" @action="save">
    <LoadingState v-if="loading" kind="lines" />
    <ErrorState v-else-if="error" title="Couldn’t load this book" :error="error" :message="error.message" @retry="reload" />
    <div v-else-if="form" class="flex flex-col gap-10">
      <Section title="Book" size="sm" :level="3">
        <div class="flex flex-col gap-6">
          <Field label="Title" :error="errors.title">
            <TextInput v-model="form.title" :maxlength="maxTitle" />
          </Field>
          <Field label="Sort title" hint="How it sorts in lists. Leave it empty to sort by the title.">
            <TextInput v-model="form.sortTitle" :maxlength="maxTitle" @input="sortTitleTouched = true" />
          </Field>
          <Field label="Subtitle">
            <TextInput v-model="form.subtitle" :maxlength="maxTitle" />
          </Field>
          <Field label="Description">
            <TextArea v-model="form.description" :maxlength="maxDescription" />
          </Field>
          <RowList
            v-model="form.contributors"
            label="Contributors"
            item-label="Contributor"
            add-label="Add contributor"
            :create="() => ({ name: '', role: 'aut' })"
          >
            <template #row="{ item, label }">
              <!-- Phones: the name alone on the first line, the role and remove on the second. -->
              <div class="w-full sm:w-auto sm:min-w-48 sm:flex-1">
                <TextInput v-model="item.name" :maxlength="maxName" :aria-label="`${label} name`" />
              </div>
              <div class="min-w-0 flex-1 sm:w-40 sm:flex-none">
                <Select v-model="item.role" :options="rolesFor(item.role)" :label="`${label} role`" fill />
              </div>
            </template>
          </RowList>
          <RowList
            v-model="form.series"
            label="Series"
            item-label="Series"
            add-label="Add series"
            :create="() => ({ name: '', position: '' })"
            :error="errors.series"
          >
            <template #row="{ item, label }">
              <!-- One line everywhere: the name shrinks; the # stays visible once a position is in. -->
              <div class="min-w-0 flex-1"><TextInput v-model="item.name" :maxlength="maxName" :aria-label="`${label} name`" /></div>
              <div class="w-24">
                <TextInput v-model="item.position" :icon="IconHash" inputmode="decimal" :aria-label="`${label} position`" />
              </div>
            </template>
          </RowList>
          <template v-if="form.comic">
            <div class="flex flex-wrap gap-6">
              <div class="min-w-32 flex-1">
                <Field :label="volumeLabel" :error="errors.comicNumbers">
                  <TextInput v-model="form.comic.volume" inputmode="decimal" />
                </Field>
              </div>
              <div class="min-w-32 flex-1">
                <Field label="Chapter" hint="Both empty makes it a Special.">
                  <TextInput v-model="form.comic.chapter" inputmode="decimal" />
                </Field>
              </div>
            </div>
            <Field label="Reading direction" hint="Not set: the series edition’s, else this device’s setting.">
              <Select v-model="form.comic.direction" :options="directionOptions" />
            </Field>
          </template>
          <Field label="Genres">
            <ChipInput v-model="form.genres" :suggestions="suggestions.genres" :maxlength="maxName" placeholder="Add a genre" />
          </Field>
          <Field label="Tags">
            <ChipInput v-model="form.tags" :suggestions="suggestions.tags" :maxlength="maxName" placeholder="Add a tag" />
          </Field>
        </div>
      </Section>

      <Section title="This edition" size="sm" :level="3">
        <div class="flex flex-col gap-6">
          <Field v-if="options.length > 1" label="Edition">
            <Select v-model="editionId" :options="options" />
          </Field>
          <template v-if="edition">
            <Field label="Publisher">
              <TextInput v-model="edition.publisher" :maxlength="maxTitle" />
            </Field>
            <div class="flex flex-wrap gap-6">
              <div class="min-w-32 flex-1">
                <Field label="Published" :error="errors.publishedYear">
                  <TextInput v-model="edition.publishedYear" inputmode="numeric" placeholder="Year" />
                </Field>
              </div>
              <div class="min-w-32 flex-1">
                <Field label="Pages" :error="errors.pageCount">
                  <TextInput v-model="edition.pageCount" inputmode="numeric" />
                </Field>
              </div>
            </div>
            <Field label="ISBN" :error="errors.isbn" hint="Changing it looks the book up on Open Library again.">
              <TextInput v-model="edition.isbn" maxlength="20" />
            </Field>
            <Field label="Language" hint="A language code, like en or fr.">
              <TextInput v-model="edition.language" :maxlength="maxLanguage" />
            </Field>
          </template>
        </div>
      </Section>
    </div>
  </Dialog>
</template>
