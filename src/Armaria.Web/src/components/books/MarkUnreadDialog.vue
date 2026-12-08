<script setup>
import { ref } from 'vue';
import Dialog from '@/ui/Dialog.vue';
import { markUnread } from './reading.js';

// Mark as unread: "forget I read it". It deletes the place in every edition, and toasts
// have no Undo, so it asks first.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  bookId: { type: [String, Number], required: true },
  editionId: { type: [String, Number], default: null },
});

const emit = defineEmits(['saved']);

const busy = ref(false);
const error = ref(null);

async function run() {
  busy.value = true;
  error.value = null;
  try {
    await markUnread(props.bookId);
    emit('saved');
    open.value = false;
  } catch (e) {
    error.value = e.message;
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <Dialog
    v-model:open="open"
    title="Mark as unread?"
    description="Your place in the book will be forgotten, in every edition."
    action="Mark as unread"
    danger
    :busy="busy"
    :error="error"
    @action="run"
  />
</template>
