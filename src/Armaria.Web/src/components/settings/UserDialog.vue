<script setup>
import { computed, reactive, ref, useId, watch } from 'vue';
import IconRotateCcw from '~icons/lucide/rotate-ccw';
import { addUser, updateUser } from '@/api/users.js';
import { useLibrariesStore } from '@/stores/libraries.js';
import Button from '@/ui/Button.vue';
import Dialog from '@/ui/Dialog.vue';
import Field from '@/ui/Field.vue';
import LoadingState from '@/ui/LoadingState.vue';
import SegmentedControl from '@/ui/SegmentedControl.vue';
import Switch from '@/ui/Switch.vue';
import TextInput from '@/ui/TextInput.vue';
import { focusFirstInvalid } from '@/ui/field.js';

// Add user (no `user`): username, password twice and role, User picked. Edit user (`user`):
// the username and role; an admin's own role can't change, so it shows disabled with a hint.
// Both have the upload switch, off for a new user; for an admin it shows on and disabled,
// since admins always can (what was set stays stored, for if they're made a user again).
// Under it, which libraries they see: an "All libraries" switch, on for a new user; off shows
// a switch for each library (on for the ones they were given; none for someone never
// limited), and a library added later stays hidden until it's switched on here. For an admin it shows on
// and disabled too, the same way.
// The libraries are fetched each time the dialog opens, and only what's on screen is saved:
// until they've arrived, the list of libraries says it's loading (or that it couldn't, with
// Try again) and can't be saved, and a save without that list on screen (All libraries on, an
// admin) sends no libraries at all, which leaves the user's as they are on the server.
// A user with e-readers gets a hint on the username: they sign in with it.
// `saved` with the user the server returned. Passwords aren't offered to password managers
// (autocomplete off): they're someone else's.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  // { id, username, role, canUpload, allLibraries, libraryIds, eReaders } when editing.
  user: { type: Object, default: null },
  // Editing yourself: the role is fixed.
  self: { type: Boolean, default: false },
});

const emit = defineEmits(['saved']);

const minLength = 8;
const maxLength = 1024;
const roles = [
  { value: 'user', label: 'User' },
  { value: 'admin', label: 'Admin' },
];
const fields = reactive({ username: '', password: '', confirm: '', role: 'user', canUpload: false, allLibraries: true, libraryIds: [] });
const errors = reactive({ username: null, password: null, confirm: null });
const dialogError = ref(null);
const librariesLabel = useId();
const busy = ref(false);
const editing = computed(() => props.user !== null);
// E-readers sign in with the username, so renaming breaks them until it's changed on each.
const readersHint = computed(() => {
  if (!props.user?.eReaders) {
    return null;
  }
  const whose = props.self ? 'Your' : 'Their';
  return `${whose} e-readers sign in with this username. Change it on each one too.`;
});

watch(open, (value) => {
  if (value) {
    Object.assign(fields, {
      username: props.user?.username ?? '',
      password: '',
      confirm: '',
      role: props.user?.role ?? 'user',
      canUpload: props.user?.canUpload ?? false,
      allLibraries: props.user?.allLibraries ?? true,
      libraryIds: [...(props.user?.libraryIds ?? [])],
    });
    loadLibraries();
    Object.assign(errors, { username: null, password: null, confirm: null });
    dialogError.value = null;
  }
});

// Every library (only admins open this dialog), fetched again each time it opens:
// `listed` is 'loading', 'ready' or 'failed' for this opening's fetch.
const libraries = useLibrariesStore();
const listed = ref('loading');
let listRequest = 0;

async function loadLibraries() {
  const request = ++listRequest;
  listed.value = 'loading';
  try {
    await libraries.load();
    if (request === listRequest) {
      listed.value = 'ready';
    }
  } catch {
    if (request === listRequest) {
      listed.value = 'failed';
    }
  }
}

function shows(library) {
  return fields.libraryIds.includes(library.id);
}

function setShown(library, shown) {
  fields.libraryIds = shown ? [...fields.libraryIds, library.id] : fields.libraryIds.filter((id) => id !== library.id);
}

// Only libraries that are still there: one removed since the user was loaded would be refused.
const shownIds = computed(() => libraries.libraries.filter(shows).map((library) => library.id));

// The list of libraries is on screen: it's what would be saved, so it has to be there.
const limiting = computed(() => fields.role !== 'admin' && !fields.allLibraries);
const waitsForLibraries = computed(() => limiting.value && listed.value !== 'ready');

const ready = computed(() => fields.username.trim() && (editing.value || (fields.password && fields.confirm)) && !waitsForLibraries.value);

async function save() {
  if (waitsForLibraries.value) {
    // Enter in a field: the same as the disabled button.
    return;
  }
  Object.assign(errors, { username: null, password: null, confirm: null });
  dialogError.value = null;
  if (!editing.value) {
    if (fields.password.length < minLength) {
      errors.password = `A password needs at least ${minLength} characters.`;
    } else if (fields.password !== fields.confirm) {
      errors.confirm = 'The passwords don’t match.';
    }
    if (errors.password || errors.confirm) {
      focusFirstInvalid();
      return;
    }
  }
  busy.value = true;
  try {
    // Without the libraries, none are sent: the server keeps the ones the user has.
    const allowed = { canUpload: fields.canUpload, allLibraries: fields.allLibraries, ...(listed.value === 'ready' ? { libraryIds: shownIds.value } : {}) };
    const saved = editing.value
      ? await updateUser(props.user.id, fields.username, fields.role, allowed)
      : await addUser(fields.username, fields.password, fields.role, allowed);
    open.value = false;
    emit('saved', saved);
  } catch (e) {
    if (e.code === 'invalid-username' || e.code === 'username-taken') {
      errors.username = e.message;
      focusFirstInvalid();
    } else if (e.code === 'invalid-password') {
      errors.password = e.message;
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
    :title="editing ? 'Edit user' : 'Add user'"
    :action="editing ? 'Save' : 'Add user'"
    :action-disabled="!ready"
    :busy="busy"
    :error="dialogError"
    @action="save"
  >
    <form class="flex flex-col gap-6" @submit.prevent="save">
      <Field label="Username" :error="errors.username" :hint="readersHint">
        <TextInput v-model="fields.username" autocomplete="off" :maxlength="64" />
      </Field>
      <template v-if="!editing">
        <Field label="Password" :error="errors.password" :hint="`At least ${minLength} characters.`">
          <TextInput v-model="fields.password" type="password" autocomplete="off" :maxlength="maxLength" />
        </Field>
        <Field label="Confirm password" :error="errors.confirm">
          <TextInput v-model="fields.confirm" type="password" autocomplete="off" :maxlength="maxLength" />
        </Field>
      </template>
      <Field label="Role" :hint="self ? 'You can’t change your own role. Another admin can.' : 'Admins manage libraries, users and the server.'">
        <SegmentedControl v-model="fields.role" :options="roles" label="Role" :disabled="self" />
      </Field>
      <Switch
        v-if="fields.role === 'admin'"
        :model-value="true"
        label="Can upload"
        hint="Admins can always add books and comics to the libraries."
        disabled
      />
      <Switch v-else v-model="fields.canUpload" label="Can upload" hint="Add books and comics to the libraries from the app." />
      <Switch v-if="fields.role === 'admin'" :model-value="true" label="All libraries" hint="Admins always see every library." disabled />
      <template v-else>
        <Switch v-model="fields.allLibraries" label="All libraries" hint="See every library, and new ones as they’re added." />
        <div v-if="!fields.allLibraries" class="flex flex-col gap-3" role="group" :aria-labelledby="librariesLabel">
          <p :id="librariesLabel" class="text-label">Libraries</p>
          <LoadingState v-if="listed === 'loading'" kind="lines" :count="2" />
          <!-- One line and a button: ErrorState is a page's worth of room, more than a part of a form has. -->
          <div v-else-if="listed === 'failed'" class="flex flex-col items-start gap-3" role="alert">
            <p class="text-body text-danger">Couldn’t load the libraries.</p>
            <Button :icon="IconRotateCcw" @click="loadLibraries">Try again</Button>
          </div>
          <template v-else>
            <Switch
              v-for="library in libraries.libraries"
              :key="library.id"
              :model-value="shows(library)"
              :label="library.name"
              @update:model-value="setShown(library, $event)"
            />
            <p v-if="libraries.libraries.length === 0" class="text-body text-on-surface-muted">There are no libraries yet.</p>
            <p v-else class="text-secondary">
              {{
                shownIds.length === 0
                  ? 'None is switched on, so they won’t see any books or comics.'
                  : 'They see only the libraries switched on here. A library added later stays hidden until you switch it on.'
              }}
            </p>
          </template>
        </div>
      </template>
      <!-- Enter in a field submits; the dialog's own button is outside the form. -->
      <div class="hidden"><Button type="submit">Save</Button></div>
    </form>
  </Dialog>
</template>
