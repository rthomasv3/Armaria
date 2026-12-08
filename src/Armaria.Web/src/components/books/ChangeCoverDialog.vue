<script setup>
import { computed, onBeforeUnmount, ref, shallowRef, watch } from 'vue';
import IconUpload from '~icons/lucide/upload';
import { listCovers, maxCoverBytes, removeCover, setCover, uploadCover } from '@/api/books.js';
import { useDialogBook } from '@/composables/useDialogBook.js';
import { platform } from '@/platform/index.js';
import Button from '@/ui/Button.vue';
import ChoiceGroup from '@/ui/ChoiceGroup.vue';
import CoverChoice from '@/ui/CoverChoice.vue';
import Dialog from '@/ui/Dialog.vue';
import ErrorState from '@/ui/ErrorState.vue';
import Field from '@/ui/Field.vue';
import LoadingState from '@/ui/LoadingState.vue';
import Select from '@/ui/Select.vue';
import TileButton from '@/ui/TileButton.vue';

// Change cover, for one edition: the current cover, the one inside the file, Open
// Library's (the edition's own, then other editions'), an upload and No cover, as tiles.
// The current one starts selected (Current is its own tile: the server doesn't say which
// Open Library cover it came from). An upload is previewed here and only sent on Save.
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

const covers = shallowRef(null);
const coversLoading = ref(false);
const coversError = ref(null);
const picked = ref(null);
const upload = shallowRef(null); // { file, src, width, height }
const busy = ref(false);
const dialogError = ref(null);
let latest = 0;

const initial = computed(() => (covers.value?.currentCoverUrl ? 'current' : 'none'));

async function loadCovers() {
  const request = ++latest;
  coversLoading.value = true;
  coversError.value = null;
  try {
    const result = await listCovers(props.bookId, editionId.value);
    if (request === latest) {
      covers.value = result;
      picked.value = result.currentCoverUrl ? 'current' : 'none';
    }
  } catch (e) {
    if (request === latest) {
      coversError.value = e;
    }
  } finally {
    if (request === latest) {
      coversLoading.value = false;
    }
  }
}

watch([book, editionId], ([b]) => {
  if (b && editionId.value) {
    covers.value = null;
    dialogError.value = null;
    dropUpload();
    loadCovers();
  }
});

const title = computed(() => book.value?.title ?? '');
const author = computed(() => book.value?.contributors.find((c) => c.role === 'aut')?.name ?? null);
const fromFile = computed(() => covers.value?.currentSource === 'embedded');

function dropUpload() {
  if (upload.value) {
    URL.revokeObjectURL(upload.value.src);
    upload.value = null;
  }
}
onBeforeUnmount(dropUpload);

// The image's own size, so its tile shows it at its shape.
function measure(src) {
  return new Promise((resolve) => {
    const image = new Image();
    image.onload = () => resolve({ width: image.naturalWidth, height: image.naturalHeight });
    image.onerror = () => resolve(null);
    image.src = src;
  });
}

async function pickUpload() {
  dialogError.value = null;
  const file = await platform.pickFile({ accept: 'image/jpeg,image/png,image/webp' });
  if (!file) {
    return;
  }
  if (file.size > maxCoverBytes) {
    dialogError.value = `Cover images can be up to ${maxCoverBytes / (1024 * 1024)} MB.`;
    return;
  }
  const src = URL.createObjectURL(file);
  const size = await measure(src);
  if (!size) {
    URL.revokeObjectURL(src);
    dialogError.value = 'That image couldn’t be read. Use a JPEG, PNG or WebP image.';
    return;
  }
  dropUpload();
  upload.value = { file, src, ...size };
  picked.value = 'upload';
}

async function save() {
  busy.value = true;
  dialogError.value = null;
  const id = editionId.value;
  try {
    let result;
    if (picked.value === 'upload') {
      result = await uploadCover(props.bookId, id, upload.value.file);
    } else if (picked.value === 'none') {
      result = await removeCover(props.bookId, id);
    } else if (picked.value === 'embedded') {
      result = await setCover(props.bookId, id, 'embedded');
    } else {
      result = await setCover(props.bookId, id, 'openlibrary', picked.value.slice('ol:'.length));
    }
    emit('saved', result);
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
    title="Change cover"
    :busy="busy"
    :action-disabled="!covers || picked === initial"
    :error="dialogError"
    @action="save"
  >
    <LoadingState v-if="loading" kind="lines" />
    <ErrorState v-else-if="error" title="Couldn’t load this book" :error="error" :message="error.message" @retry="reload" />
    <div v-else-if="book" class="flex flex-col gap-6">
      <Field v-if="options.length > 1" label="Edition">
        <Select v-model="editionId" :options="options" />
      </Field>

      <LoadingState v-if="coversLoading && !covers" kind="lines" :count="3" />
      <ErrorState v-else-if="coversError" title="Couldn’t load the covers" :error="coversError" :message="coversError.message" @retry="loadCovers" />
      <template v-else-if="covers">
        <ChoiceGroup v-model="picked" label="Cover" class="grid grid-cols-3 gap-2 sm:grid-cols-4">
          <CoverChoice
            v-if="covers.currentCoverUrl"
            value="current"
            :label="fromFile ? 'Current, from the file' : 'Current'"
            :cover="{ src: covers.currentCoverUrl, width: edition?.coverWidth, height: edition?.coverHeight }"
            :title="title"
            :author="author"
          />
          <CoverChoice
            v-if="covers.embeddedCoverUrl && !fromFile"
            value="embedded"
            label="From the file"
            :cover="{ src: covers.embeddedCoverUrl }"
            :title="title"
            :author="author"
          />
          <CoverChoice
            v-for="cover in covers.openLibrary"
            :key="cover.coverId"
            :value="`ol:${cover.coverId}`"
            :label="cover.fromEdition ? 'Open Library' : 'Open Library, other edition'"
            :cover="{ src: cover.previewUrl }"
            :title="title"
            :author="author"
          />
          <CoverChoice v-if="upload" value="upload" label="Your upload" :cover="upload" :title="title" :author="author" />
          <TileButton :icon="IconUpload" :label="upload ? 'Upload another' : 'Upload'" @click="pickUpload" />
          <CoverChoice value="none" :label="covers.currentCoverUrl ? 'No cover' : 'Current: no cover'" :title="title" :author="author" />
        </ChoiceGroup>

        <p v-if="covers.openLibraryUnavailable" class="flex flex-wrap items-center gap-3 text-body text-on-surface-muted">
          Open Library couldn’t be reached, so its covers aren’t shown.
          <Button size="sm" :loading="coversLoading" @click="loadCovers">Try again</Button>
        </p>
      </template>
    </div>
  </Dialog>
</template>
