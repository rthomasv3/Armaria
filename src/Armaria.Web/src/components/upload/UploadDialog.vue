<script setup>
import { computed, nextTick, reactive, ref, shallowRef, watch } from 'vue';
import IconBan from '~icons/lucide/ban';
import IconCircleCheck from '~icons/lucide/circle-check';
import IconHash from '~icons/lucide/hash';
import IconPencilLine from '~icons/lucide/pencil-line';
import { addUpload, cancelUpload, checkLibrary, getUpload, previewUpload, sendPiece, startUpload } from '@/api/uploads.js';
import { sizeText } from '@/offline/sizes.js';
import { useLibrariesStore } from '@/stores/libraries.js';
import BookCover from '@/ui/BookCover.vue';
import Button from '@/ui/Button.vue';
import Dialog from '@/ui/Dialog.vue';
import DownloadRow from '@/ui/DownloadRow.vue';
import Field from '@/ui/Field.vue';
import FileDrop from '@/ui/FileDrop.vue';
import Notice from '@/ui/Notice.vue';
import RowList from '@/ui/RowList.vue';
import SegmentedControl from '@/ui/SegmentedControl.vue';
import Select from '@/ui/Select.vue';
import TextInput from '@/ui/TextInput.vue';
import TextLink from '@/ui/TextLink.vue';
import { toast } from '@/ui/toast.js';

// Upload: one file into a library. The library is chosen first (its folder is tried with
// a real write, fresh every time), then the file is sent in pieces and read by the server,
// which says what adding it would do; the fields that identify it can be corrected, and
// the outcome is asked again a moment after each edit. Nothing is in the library until
// "Add to library". Closing the dialog, or choosing another file, deletes what was sent.
//
// With `request.book` ("Add a file" on a book's page) the file is for that book: no
// library to choose, and the book's name is shown instead of fields. The first check also
// asks whether that book can take a file (one whose file is loose can't), and the server
// never adds the file as, or to, another book.
const props = defineProps({
  // { libraryId, book: null | { id, title }, edition: null | a name to start with }
  request: { type: Object, required: true },
});

const emit = defineEmits(['close']);

const libraries = useLibrariesStore();
const open = ref(true);

const libraryId = ref(props.request.libraryId);
const library = computed(() => libraries.byId(libraryId.value));
const comics = computed(() => library.value?.type === 'comics');
const libraryOptions = computed(() => libraries.libraries.map((l) => ({ value: l.id, label: l.name })));
const book = computed(() => props.request.book);

// checking | blocked | pick | uploading | reading | preview
const step = ref('checking');
const blocked = ref(null);
const file = shallowRef(null);
const upload = shallowRef(null);
const progress = ref(0);
const preview = shallowRef(null);
const error = ref(null);
const adding = ref(false);
// An edit the server hasn't answered for yet: Add waits for it.
const pending = ref(false);
// Once the edition field has shown it stays, so typing in it never takes it away.
const showEdition = ref(false);

const form = reactive({ title: '', authors: [], series: [], edition: '', comicSeries: '', kind: 'none', number: '' });

const kinds = [
  { value: 'volume', label: 'Volume' },
  { value: 'chapter', label: 'Chapter' },
  { value: 'issue', label: 'Issue' },
  { value: 'none', label: 'None' },
];

// Everything asynchronous belongs to one attempt; a new library, another file or closing
// starts the next, and whatever was still on its way for the old one is dropped.
let attempt = 0;
let editTimer = null;
let asked = 0;
// The form is being filled from the server's answer, not edited.
let filling = false;

function wait(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

function problemText(e) {
  if (e.unreachable) {
    return 'The server can’t be reached right now.';
  }
  return e.status === 404 ? 'The upload was interrupted. Choose the file again.' : e.message;
}

// What was sent is deleted; nobody waits for the answer.
function discard() {
  const sent = upload.value;
  upload.value = null;
  if (sent) {
    cancelUpload(sent.id).catch(() => {});
  }
}

function reset() {
  clearTimeout(editTimer);
  pending.value = false;
  preview.value = null;
  file.value = null;
  error.value = null;
  showEdition.value = false;
}

async function check() {
  const mine = ++attempt;
  discard();
  reset();
  step.value = 'checking';
  blocked.value = null;
  try {
    const result = await checkLibrary(libraryId.value, book.value?.id ?? null);
    if (mine === attempt) {
      const title = result.reason === 'loose-book' ? 'Can’t be added to this book' : `Armaria can’t add files to ${library.value?.name ?? 'this library'}`;
      blocked.value = result.writable ? null : { title, message: result.message };
      step.value = result.writable ? 'pick' : 'blocked';
    }
  } catch (e) {
    if (mine === attempt) {
      blocked.value = { title: 'Couldn’t check this library', message: problemText(e) };
      step.value = 'blocked';
    }
  }
}

// One piece at a time. A piece that fails is tried again from where the server says the
// file stands, three times, before giving up.
async function sendAll(mine) {
  const sending = upload.value;
  let offset = sending.received;
  let failures = 0;
  while (offset < file.value.size && mine === attempt) {
    try {
      const result = await sendPiece(sending.id, offset, file.value.slice(offset, offset + sending.pieceSize));
      offset = result.received;
      failures = 0;
      if (mine === attempt) {
        progress.value = offset / file.value.size;
      }
    } catch (e) {
      failures += 1;
      if (mine !== attempt) {
        return;
      }
      if (failures > 3 || !(e.unreachable || e.status >= 500 || e.code === 'wrong-offset')) {
        throw e;
      }
      await wait(1000 * failures);
      try {
        offset = (await getUpload(sending.id)).received;
      } catch (again) {
        if (!again.unreachable) {
          throw again;
        }
      }
    }
  }
}

function firstRequest() {
  return { bookId: book.value?.id ?? null, fields: book.value && props.request.edition ? { edition: props.request.edition } : null };
}

async function pick(picked) {
  const mine = ++attempt;
  discard();
  reset();
  file.value = picked;
  progress.value = 0;
  step.value = 'uploading';
  try {
    const started = await startUpload(libraryId.value, picked.name, picked.size);
    if (mine !== attempt) {
      cancelUpload(started.id).catch(() => {});
      return;
    }
    upload.value = started;
    await sendAll(mine);
    if (mine !== attempt) {
      return;
    }
    step.value = 'reading';
    const first = await previewUpload(started.id, firstRequest());
    if (mine === attempt) {
      await show(first, true);
      step.value = 'preview';
    }
  } catch (e) {
    if (mine === attempt) {
      discard();
      reset();
      error.value = problemText(e);
      step.value = 'pick';
    }
  }
}

// "1", "2.5"; anything else is no position.
function position(text) {
  const trimmed = String(text ?? '').trim();
  return /^\d+(\.\d+)?$/.test(trimmed) ? Number(trimmed) : null;
}

function currentRequest() {
  return {
    bookId: book.value?.id ?? null,
    fields: {
      title: form.title,
      authors: form.authors.map((a) => a.name),
      series: form.series.filter((s) => s.name.trim()).map((s) => ({ name: s.name, position: position(s.position) })),
      edition: form.edition,
      comicSeries: form.comicSeries,
      kind: form.kind,
      number: form.number,
    },
  };
}

// `fill`: the fields are the server's (the file's own details, the first time); after
// that they're the uploader's and only the outcome is taken.
async function show(result, fill) {
  preview.value = result;
  error.value = null;
  showEdition.value = showEdition.value || result.outcome.needsEdition || Boolean(result.fields.edition);
  if (fill) {
    filling = true;
    form.title = result.fields.title ?? '';
    form.authors = result.fields.authors.map((name) => ({ name }));
    form.series = result.fields.series.map((s) => ({ name: s.name, position: s.position === null ? '' : String(s.position) }));
    form.edition = result.fields.edition ?? '';
    form.comicSeries = result.fields.comicSeries ?? '';
    form.kind = result.fields.kind;
    form.number = result.fields.number ?? '';
    await nextTick();
    filling = false;
  }
}

async function refresh() {
  const mine = attempt;
  const ask = ++asked;
  try {
    const result = await previewUpload(upload.value.id, currentRequest());
    if (mine === attempt && ask === asked) {
      await show(result, false);
    }
  } catch (e) {
    if (mine === attempt && ask === asked) {
      error.value = problemText(e);
    }
  } finally {
    if (mine === attempt && ask === asked) {
      pending.value = false;
    }
  }
}

watch(
  form,
  () => {
    if (step.value === 'preview' && !filling && upload.value) {
      pending.value = true;
      clearTimeout(editTimer);
      editTimer = setTimeout(refresh, 350);
    }
  },
  { deep: true },
);

const outcome = computed(() => preview.value?.outcome ?? null);
const outcomeIcon = computed(() => ({ add: IconCircleCheck, ask: IconPencilLine, stop: IconBan })[outcome.value?.kind]);
const canAdd = computed(() => step.value === 'preview' && outcome.value?.kind === 'add' && !pending.value);
const formatName = computed(() => (preview.value?.format ?? file.value?.name.split('.').pop() ?? '').toUpperCase());
const fileDetail = computed(() => [formatName.value, sizeText(file.value?.size ?? 0), book.value ? null : `to ${library.value?.name}`].filter(Boolean).join(' · '));
const sentText = computed(() => {
  const size = file.value?.size ?? 0;
  return `${Math.round(progress.value * 100)}% · ${sizeText(size * progress.value)} of ${sizeText(size)}`;
});
// Shown, not edited: the book the file is for, or a file that can't be added anyway.
const fixedDetails = computed(() => Boolean(book.value) || outcome.value?.kind === 'stop');
const comicPlace = computed(() => (form.kind === 'none' || !form.number ? null : `${kinds.find((k) => k.value === form.kind).label} ${form.number}`));
const fixedTitle = computed(() => book.value?.title ?? (comics.value ? form.comicSeries : form.title));
const fixedDetail = computed(() => {
  if (comics.value) {
    return book.value ? [form.comicSeries, comicPlace.value].filter(Boolean).join(' · ') : comicPlace.value;
  }
  return form.authors.map((a) => a.name).join(', ');
});

async function add() {
  adding.value = true;
  error.value = null;
  clearTimeout(editTimer);
  try {
    const added = await addUpload(upload.value.id, currentRequest());
    // It's in the library: nothing to delete on the way out.
    upload.value = null;
    if (book.value) {
      toast(`Added the ${formatName.value} to “${added.title}”`);
    } else {
      toast(`Added “${added.title}” to ${library.value?.name}`, { to: `/books/${added.bookId}`, label: 'View' });
    }
    open.value = false;
  } catch (e) {
    if (e.code === 'not-addable' || e.code === 'name-taken') {
      // Something changed since the outcome was shown: show what it is now.
      await refresh();
    } else {
      error.value = e.status === 404 ? 'This upload has expired. Choose the file again.' : problemText(e);
    }
  } finally {
    adding.value = false;
  }
}

// The library was removed, or taken from this user, while the dialog is open: it closes,
// saying why (what was sent is deleted, as on any close).
watch(library, (now, before) => {
  if (before && !now && libraries.loaded && open.value) {
    open.value = false;
    toast('This library isn’t here any more');
  }
});

watch(open, (value) => {
  if (!value) {
    attempt += 1;
    clearTimeout(editTimer);
    discard();
    emit('close');
  }
});

check();
</script>

<template>
  <Dialog
    v-model:open="open"
    :title="book ? 'Add a file' : 'Upload'"
    :description="book ? `For “${book.title}”` : null"
    :action="book ? 'Add file' : 'Add to library'"
    :action-disabled="!canAdd"
    :busy="adding"
    :error="error"
    @action="add"
  >
    <div class="flex flex-col gap-6">
      <template v-if="step !== 'preview'">
        <Field v-if="!book" label="Library">
          <Select v-model="libraryId" :options="libraryOptions" :disabled="step === 'uploading' || step === 'reading'" fill @update:model-value="check" />
        </Field>
        <!-- The file's progress takes the picker's place at the same height, so the dialog doesn't jump. -->
        <ul v-if="step === 'uploading' || step === 'reading'" class="flex min-h-44 flex-col justify-center rounded-card border border-popover-edge px-6">
          <DownloadRow :title="file.name" :detail="step === 'reading' ? 'Reading the file…' : sentText" :progress="step === 'reading' ? 1 : progress">
            <template #actions>
              <Button size="sm" @click="check">Stop</Button>
            </template>
          </DownloadRow>
        </ul>
        <FileDrop
          v-else
          :label="comics ? 'Drop a comic here' : 'Drop a book here'"
          :hint="comics ? 'CBZ, EPUB or PDF, up to 1 GB' : 'EPUB, AZW3, MOBI or PDF, up to 1 GB'"
          :busy="step === 'checking' ? 'Checking this library’s folder…' : null"
          :problem="step === 'blocked' ? blocked : null"
          @pick="pick"
          @several="error = 'One file at a time. Drop them one by one.'"
        />
      </template>

      <template v-else>
        <div class="flex min-w-0 items-center gap-4">
          <div class="flex min-w-0 flex-1 flex-col">
            <p class="ellipsis text-label">{{ file.name }}</p>
            <p class="ellipsis text-secondary">{{ fileDetail }}</p>
          </div>
          <Button size="sm" :disabled="adding" @click="check">Choose another</Button>
        </div>

        <div class="flex flex-col gap-6 sm:flex-row">
          <div class="w-28 shrink-0">
            <BookCover
              :src="preview.cover?.url"
              :width="preview.cover?.width"
              :height="preview.cover?.height"
              :title="fixedTitle || file.name"
              :author="comics ? null : form.authors[0]?.name"
              eager
            />
          </div>

          <div v-if="fixedDetails" class="flex min-w-0 flex-1 flex-col gap-6">
            <div class="flex min-w-0 flex-col gap-1">
              <p class="text-subheading">{{ fixedTitle }}</p>
              <p v-if="fixedDetail" class="text-secondary">{{ fixedDetail }}</p>
            </div>
            <Field v-if="book && showEdition" label="Edition name" hint="Like “Collector’s Edition” or “Illustrated”.">
              <TextInput v-model="form.edition" maxlength="200" />
            </Field>
          </div>

          <div v-else-if="comics" class="flex min-w-0 flex-1 flex-col gap-6">
            <Field label="Series" hint="A series already in this library is matched whatever its capitals.">
              <TextInput v-model="form.comicSeries" maxlength="200" />
            </Field>
            <!-- Phones: the four kinds take the line, the number goes under them. -->
            <div class="flex flex-wrap items-end gap-x-4 gap-y-6">
              <div class="w-full sm:w-auto sm:min-w-0 sm:flex-1">
                <Field label="This file is a">
                  <SegmentedControl v-model="form.kind" :options="kinds" label="Kind" fill />
                </Field>
              </div>
              <div class="w-20">
                <Field label="Number">
                  <TextInput v-model="form.number" :icon="IconHash" inputmode="decimal" maxlength="10" :disabled="form.kind === 'none'" />
                </Field>
              </div>
            </div>
            <!-- A name without a number is all title to the naming rules: no room for an edition. -->
            <Field label="Edition" hint="Usually empty. A name like “Color” keeps this file apart from the usual one.">
              <TextInput v-model="form.edition" maxlength="200" :disabled="form.kind === 'none'" />
            </Field>
          </div>

          <div v-else class="flex min-w-0 flex-1 flex-col gap-6">
            <Field label="Title">
              <TextInput v-model="form.title" maxlength="500" />
            </Field>
            <RowList v-model="form.authors" label="Authors" item-label="Author" add-label="Add author" :create="() => ({ name: '' })">
              <template #row="{ item, label }">
                <div class="min-w-0 flex-1"><TextInput v-model="item.name" maxlength="200" :aria-label="`${label} name`" /></div>
              </template>
            </RowList>
            <RowList v-model="form.series" label="Series" item-label="Series" add-label="Add series" :create="() => ({ name: '', position: '' })">
              <template #row="{ item, label }">
                <div class="min-w-0 flex-1"><TextInput v-model="item.name" maxlength="200" :aria-label="`${label} name`" /></div>
                <div class="w-24">
                  <TextInput v-model="item.position" :icon="IconHash" inputmode="decimal" :aria-label="`${label} position`" />
                </div>
              </template>
            </RowList>
            <Field v-if="showEdition" label="Edition name" hint="Like “Collector’s Edition” or “Illustrated”.">
              <TextInput v-model="form.edition" maxlength="200" />
            </Field>
          </div>
        </div>

        <div aria-live="polite">
          <Notice :title="outcome.title" :icon="outcomeIcon">
            <p v-if="outcome.detail">{{ outcome.detail }}</p>
            <p v-if="outcome.kind === 'add' && outcome.path" class="break-words">Saved as {{ outcome.path }}</p>
            <p v-if="outcome.kind === 'stop' && outcome.book"><TextLink :to="`/books/${outcome.book.id}`">Open {{ outcome.book.title }}</TextLink></p>
          </Notice>
        </div>
      </template>
    </div>
  </Dialog>
</template>
