<script setup>
import { computed, reactive, ref, watch } from 'vue';
import { addUser, updateUser } from '@/api/users.js';
import Button from '@/ui/Button.vue';
import Dialog from '@/ui/Dialog.vue';
import Field from '@/ui/Field.vue';
import SegmentedControl from '@/ui/SegmentedControl.vue';
import Switch from '@/ui/Switch.vue';
import TextInput from '@/ui/TextInput.vue';
import { focusFirstInvalid } from '@/ui/field.js';

// Add user (no `user`): username, password twice and role, User picked. Edit user (`user`):
// the username and role; an admin's own role can't change, so it shows disabled with a hint.
// Both have the upload switch, off for a new user; for an admin it shows on and disabled,
// since admins always can (what was set stays stored, for if they're made a user again).
// A user with e-readers gets a hint on the username: they sign in with it.
// `saved` with the user the server returned. Passwords aren't offered to password managers
// (autocomplete off): they're someone else's.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  // { id, username, role, canUpload, eReaders } when editing.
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
const fields = reactive({ username: '', password: '', confirm: '', role: 'user', canUpload: false });
const errors = reactive({ username: null, password: null, confirm: null });
const dialogError = ref(null);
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
    });
    Object.assign(errors, { username: null, password: null, confirm: null });
    dialogError.value = null;
  }
});

const ready = computed(() => fields.username.trim() && (editing.value || (fields.password && fields.confirm)));

async function save() {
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
    const saved = editing.value
      ? await updateUser(props.user.id, fields.username, fields.role, fields.canUpload)
      : await addUser(fields.username, fields.password, fields.role, fields.canUpload);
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
      <!-- Enter in a field submits; the dialog's own button is outside the form. -->
      <div class="hidden"><Button type="submit">Save</Button></div>
    </form>
  </Dialog>
</template>
