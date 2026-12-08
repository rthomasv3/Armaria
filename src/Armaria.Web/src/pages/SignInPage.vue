<script setup>
import { ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { ApiError } from '@/api/client.js';
import { signIn } from '@/api/sessions.js';
import AuthLayout from '@/components/AuthLayout.vue';
import { safeRedirect } from '@/router.js';
import { useSessionStore } from '@/stores/session.js';
import Button from '@/ui/Button.vue';
import Field from '@/ui/Field.vue';
import TextInput from '@/ui/TextInput.vue';

const route = useRoute();
const router = useRouter();
const session = useSessionStore();

const username = ref('');
const password = ref('');
const error = ref(null);
const busy = ref(false);

async function submit() {
  error.value = null;
  busy.value = true;
  try {
    session.signedIn(await signIn(username.value, password.value));
    await router.replace(safeRedirect(route.query.redirect));
  } catch (e) {
    error.value =
      e instanceof ApiError && e.status === 429
        ? 'Too many attempts. Wait a minute, then try again.'
        : e.message;
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <AuthLayout title="Sign in">
    <form class="flex flex-col gap-5" @submit.prevent="submit">
      <Field label="Username">
        <TextInput v-model="username" autocomplete="username" autocapitalize="none" spellcheck="false" required autofocus />
      </Field>
      <Field label="Password">
        <TextInput v-model="password" type="password" autocomplete="current-password" required />
      </Field>
      <p v-if="error" class="text-body text-danger" role="alert">{{ error }}</p>
      <Button type="submit" variant="primary" :loading="busy">Sign in</Button>
    </form>
  </AuthLayout>
</template>
