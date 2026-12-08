<script setup>
import { computed, reactive, ref, watch } from 'vue';
import { changePassword } from '@/api/users.js';
import Button from '@/ui/Button.vue';
import Dialog from '@/ui/Dialog.vue';
import Field from '@/ui/Field.vue';
import TextInput from '@/ui/TextInput.vue';
import { focusFirstInvalid } from '@/ui/field.js';
import { toast } from '@/ui/toast.js';

// Change your password: the current one, then the new one twice. It's a real form with
// the autocomplete hints (and the username, hidden) so password managers offer to save
// the new one. Success signs out every other session; a toast says so.
const open = defineModel('open', { type: Boolean, default: false });

defineProps({
  username: { type: String, required: true },
});

const minLength = 8;
const maxLength = 1024;
const fields = reactive({ current: '', next: '', confirm: '' });
const errors = reactive({ current: null, next: null, confirm: null });
const dialogError = ref(null);
const busy = ref(false);

watch(open, (value) => {
  if (value) {
    Object.assign(fields, { current: '', next: '', confirm: '' });
    Object.assign(errors, { current: null, next: null, confirm: null });
    dialogError.value = null;
  }
});

const ready = computed(() => fields.current && fields.next && fields.confirm);

async function save() {
  Object.assign(errors, { current: null, next: null, confirm: null });
  dialogError.value = null;
  if (fields.next.length < minLength) {
    errors.next = `A password needs at least ${minLength} characters.`;
    focusFirstInvalid();
    return;
  }
  if (fields.next !== fields.confirm) {
    errors.confirm = 'The passwords don’t match.';
    focusFirstInvalid();
    return;
  }
  busy.value = true;
  try {
    await changePassword(fields.current, fields.next);
    open.value = false;
    toast('Password changed. You’ve been signed out on your other devices.');
  } catch (e) {
    if (e.code === 'wrong-password') {
      errors.current = e.message;
      focusFirstInvalid();
    } else if (e.code === 'invalid-password') {
      errors.next = e.message;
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
  <Dialog v-model:open="open" title="Change password" action="Change password" :action-disabled="!ready" :busy="busy" :error="dialogError" @action="save">
    <form class="flex flex-col gap-6" @submit.prevent="save">
      <div class="sr-only" aria-hidden="true">
        <TextInput :model-value="username" autocomplete="username" readonly tabindex="-1" />
      </div>
      <Field label="Current password" :error="errors.current">
        <TextInput v-model="fields.current" type="password" autocomplete="current-password" :maxlength="maxLength" />
      </Field>
      <Field label="New password" :error="errors.next" :hint="`At least ${minLength} characters.`">
        <TextInput v-model="fields.next" type="password" autocomplete="new-password" :maxlength="maxLength" />
      </Field>
      <Field label="Confirm new password" :error="errors.confirm">
        <TextInput v-model="fields.confirm" type="password" autocomplete="new-password" :maxlength="maxLength" />
      </Field>
      <!-- Enter in a field submits; the dialog's own button is outside the form. -->
      <div class="hidden"><Button type="submit">Change password</Button></div>
    </form>
  </Dialog>
</template>
