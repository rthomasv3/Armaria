<script setup>
import { ref, watch } from 'vue';
import { deleteUser } from '@/api/users.js';
import Dialog from '@/ui/Dialog.vue';

// Delete user: says what goes with them (their reading, bookmarks, settings and devices)
// and that the books stay. The action is red. `deleted` once the server has done it.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  // { id, username }
  user: { type: Object, required: true },
});

const emit = defineEmits(['deleted']);

const busy = ref(false);
const error = ref(null);

watch(open, (value) => {
  if (value) {
    error.value = null;
  }
});

async function remove() {
  busy.value = true;
  error.value = null;
  try {
    await deleteUser(props.user.id);
    open.value = false;
    emit('deleted');
  } catch (e) {
    error.value = e.message;
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <Dialog v-model:open="open" :title="`Delete ${user.username}?`" action="Delete user" danger :busy="busy" :error="error" @action="remove">
    <p class="text-body">
      {{ user.username }} will be signed out everywhere, and their reading progress, bookmarks, reading settings and devices will be
      deleted. This can’t be undone. The books stay in the library.
    </p>
  </Dialog>
</template>
