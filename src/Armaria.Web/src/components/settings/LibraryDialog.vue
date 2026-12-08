<script setup>
import { computed, reactive, ref, watch } from 'vue';
import { createLibrary, listFolders, updateLibrary } from '@/api/libraries.js';
import { focusFirstInvalid } from '@/ui/field.js';
import Dialog from '@/ui/Dialog.vue';
import Field from '@/ui/Field.vue';
import FolderBrowser from '@/ui/FolderBrowser.vue';
import Select from '@/ui/Select.vue';
import TextInput from '@/ui/TextInput.vue';

// Add library (no `library`) or Edit library: name, type (fixed once added) and the root
// folder, typed or picked by tapping through the server's folders. Editing, the browser
// starts at the root's parent with the root marked; adding, at /library (or /). Opening a
// folder in the browser makes it the root. `saved` gets the library the server returned.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  // { id, name, type, rootPath } to edit; null to add.
  library: { type: Object, default: null },
});

const emit = defineEmits(['saved']);

const types = [
  { value: 'books', label: 'Books' },
  { value: 'comics', label: 'Comics' },
];

const fields = reactive({ name: '', type: 'books', rootPath: '' });
const errors = reactive({ name: null, rootPath: null });
const dialogError = ref(null);
const busy = ref(false);
const browser = reactive({ path: null, parent: null, folders: [], loading: false, error: null });
let latest = 0;

const editing = computed(() => props.library !== null);
// Editing with nothing changed: nothing to save (as in Edit metadata).
const unchanged = computed(
  () => editing.value && fields.name.trim() === props.library.name && fields.rootPath.trim() === props.library.rootPath,
);

watch(open, (value) => {
  if (value) {
    Object.assign(fields, {
      name: props.library?.name ?? '',
      type: props.library?.type ?? 'books',
      rootPath: props.library?.rootPath ?? '',
    });
    Object.assign(errors, { name: null, rootPath: null });
    dialogError.value = null;
    Object.assign(browser, { path: null, parent: null, folders: [], error: null });
    // Editing starts beside the current root (marked), so a tap doesn't silently move the
    // root into one of its own folders.
    const root = props.library?.rootPath ?? null;
    browse(root ? root.replace(/\/[^/]+$/, '') || '/' : null, false);
  }
});

// Lists a folder; `choose` also makes it the root folder (a tap in the browser).
async function browse(path, choose = true) {
  const request = ++latest;
  browser.loading = true;
  browser.error = null;
  try {
    const listing = await listFolders(path);
    if (request === latest) {
      Object.assign(browser, { path: listing.path, parent: listing.parent, folders: listing.folders });
      if (choose) {
        fields.rootPath = listing.path;
        errors.rootPath = null;
      }
    }
  } catch (e) {
    if (request === latest) {
      browser.error = e.message;
    }
  } finally {
    if (request === latest) {
      browser.loading = false;
    }
  }
}

// A typed path is browsed to once the field is left, when it's a folder there.
function browseTyped() {
  const typed = fields.rootPath.trim();
  if (typed && typed !== browser.path) {
    browse(typed, false);
  }
}

const fieldFor = {
  'invalid-library-name': 'name',
  'library-name-taken': 'name',
  'invalid-root-path': 'rootPath',
  'root-not-found': 'rootPath',
  'root-overlaps': 'rootPath',
};

async function save() {
  Object.assign(errors, { name: null, rootPath: null });
  dialogError.value = null;
  busy.value = true;
  try {
    const saved = editing.value
      ? await updateLibrary(props.library.id, fields.name, fields.rootPath)
      : await createLibrary(fields.name, fields.rootPath, fields.type);
    emit('saved', saved);
    open.value = false;
  } catch (e) {
    const field = fieldFor[e.code];
    if (field) {
      errors[field] = e.message;
      focusFirstInvalid();
    } else {
      dialogError.value = e.message;
    }
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <Dialog
    v-model:open="open"
    :title="editing ? 'Edit library' : 'Add library'"
    :action="editing ? 'Save' : 'Add library'"
    :action-disabled="!fields.name.trim() || !fields.rootPath.trim() || unchanged"
    :busy="busy"
    :error="dialogError"
    @action="save"
  >
    <!-- On phones the folder browser takes the space left below the fields (at least a few
         rows); from the sidebar's width up it has a fixed height. -->
    <div class="flex h-full flex-col gap-6">
      <Field label="Name" :error="errors.name">
        <TextInput v-model="fields.name" maxlength="100" />
      </Field>
      <Field label="Type" :hint="editing ? 'The type can’t be changed after a library is added.' : null">
        <Select v-model="fields.type" :options="types" :disabled="editing" fill />
      </Field>
      <div class="flex min-h-0 flex-1 flex-col gap-3 md:flex-none">
        <Field
          label="Root folder"
          :error="errors.rootPath"
          :hint="editing ? 'If the share moved, point this at its new place. Books whose files keep the same paths inside it keep their progress.' : 'Type a path, or pick a folder below.'"
        >
          <TextInput v-model="fields.rootPath" autocomplete="off" spellcheck="false" @blur="browseTyped" />
        </Field>
        <FolderBrowser
          class="min-h-48 flex-1 md:h-64 md:flex-none"
          :path="browser.path"
          :parent="browser.parent"
          :selected="fields.rootPath"
          :folders="browser.folders"
          :loading="browser.loading"
          :error="browser.error"
          @open="browse"
        />
      </div>
    </div>
  </Dialog>
</template>
