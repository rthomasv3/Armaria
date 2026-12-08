<script setup>
import { reactive, ref } from 'vue';
import { useRouter } from 'vue-router';
import { ApiError } from '@/api/client.js';
import { completeSetup } from '@/api/setup.js';
import AuthLayout from '@/components/AuthLayout.vue';
import { useSessionStore } from '@/stores/session.js';
import Button from '@/ui/Button.vue';
import Field from '@/ui/Field.vue';
import TextInput from '@/ui/TextInput.vue';

// First run: create the admin account. Completing it signs the admin in, and they
// land on Home (whose empty state offers to add a library).
const router = useRouter();
const session = useSessionStore();

const form = reactive({ setupCode: '', username: '', password: '', confirm: '' });
const errors = reactive({ setupCode: null, username: null, password: null, confirm: null });
const formError = ref(null);
const busy = ref(false);

// The server's problem codes that belong to one field.
const fieldForCode = {
  'invalid-setup-code': 'setupCode',
  'invalid-username': 'username',
  'invalid-password': 'password',
};

function clearErrors() {
  Object.keys(errors).forEach((key) => (errors[key] = null));
  formError.value = null;
}

async function submit() {
  clearErrors();
  if (form.password !== form.confirm) {
    errors.confirm = 'The passwords don’t match.';
    return;
  }
  busy.value = true;
  try {
    session.signedIn(await completeSetup(form.setupCode.trim(), form.username, form.password));
    await router.replace('/');
  } catch (e) {
    const field = e instanceof ApiError ? fieldForCode[e.code] : null;
    if (field) {
      errors[field] = e.message;
    } else if (e instanceof ApiError && e.code === 'setup-complete') {
      // Someone finished setup first: sign in instead.
      session.clear();
      await router.replace({ name: 'sign-in' });
    } else {
      formError.value =
        e instanceof ApiError && e.status === 429 ? 'Too many attempts. Wait a minute, then try again.' : e.message;
    }
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <AuthLayout title="Set up Armaria">
    <p class="text-body text-on-surface-muted">Create the admin account. You can add other people later.</p>
    <form class="flex flex-col gap-5" @submit.prevent="submit">
      <Field
        label="Setup code"
        hint="It’s in the server’s log, or it’s the value of ARMARIA_SETUP_CODE if you set one."
        :error="errors.setupCode"
      >
        <TextInput v-model="form.setupCode" autocomplete="off" autocapitalize="none" spellcheck="false" required autofocus />
      </Field>
      <Field label="Username" :error="errors.username">
        <TextInput v-model="form.username" autocomplete="username" autocapitalize="none" spellcheck="false" required />
      </Field>
      <Field label="Password" hint="At least 8 characters." :error="errors.password">
        <TextInput v-model="form.password" type="password" autocomplete="new-password" minlength="8" required />
      </Field>
      <Field label="Confirm password" :error="errors.confirm">
        <TextInput v-model="form.confirm" type="password" autocomplete="new-password" required />
      </Field>
      <p v-if="formError" class="text-body text-danger" role="alert">{{ formError }}</p>
      <Button type="submit" variant="primary" :loading="busy">Create admin account</Button>
    </form>
  </AuthLayout>
</template>
