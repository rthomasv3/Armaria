<script setup>
import { computed, reactive, ref, watch } from 'vue';
import { resetPassword } from '@/api/users.js';
import Button from '@/ui/Button.vue';
import Dialog from '@/ui/Dialog.vue';
import Field from '@/ui/Field.vue';
import TextInput from '@/ui/TextInput.vue';
import { focusFirstInvalid } from '@/ui/field.js';
import { toast } from '@/ui/toast.js';

// An admin sets a new password for someone else (who forgot theirs). It signs them out
// everywhere, which the dialog says first and the toast after; their e-reader device
// passwords keep working. Not offered to password managers (autocomplete off).
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  // { id, username }
  user: { type: Object, required: true },
});

const minLength = 8;
const maxLength = 1024;
const fields = reactive({ password: '', confirm: '' });
const errors = reactive({ password: null, confirm: null });
const dialogError = ref(null);
const busy = ref(false);

watch(open, (value) => {
  if (value) {
    Object.assign(fields, { password: '', confirm: '' });
    Object.assign(errors, { password: null, confirm: null });
    dialogError.value = null;
  }
});

const ready = computed(() => fields.password && fields.confirm);

async function save() {
  Object.assign(errors, { password: null, confirm: null });
  dialogError.value = null;
  if (fields.password.length < minLength) {
    errors.password = `A password needs at least ${minLength} characters.`;
    focusFirstInvalid();
    return;
  }
  if (fields.password !== fields.confirm) {
    errors.confirm = 'The passwords don’t match.';
    focusFirstInvalid();
    return;
  }
  busy.value = true;
  try {
    await resetPassword(props.user.id, fields.password);
    open.value = false;
    toast(`Password reset. ${props.user.username} has been signed out everywhere.`);
  } catch (e) {
    if (e.code === 'invalid-password') {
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
    :title="`Reset ${user.username}’s password`"
    :description="`${user.username} will be signed out everywhere and will need the new password to sign in again.`"
    action="Reset password"
    :action-disabled="!ready"
    :busy="busy"
    :error="dialogError"
    @action="save"
  >
    <form class="flex flex-col gap-6" @submit.prevent="save">
      <Field label="New password" :error="errors.password" :hint="`At least ${minLength} characters.`">
        <TextInput v-model="fields.password" type="password" autocomplete="off" :maxlength="maxLength" />
      </Field>
      <Field label="Confirm new password" :error="errors.confirm">
        <TextInput v-model="fields.confirm" type="password" autocomplete="off" :maxlength="maxLength" />
      </Field>
      <div class="hidden"><Button type="submit">Reset password</Button></div>
    </form>
  </Dialog>
</template>
