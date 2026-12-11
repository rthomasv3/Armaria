<script setup>
import { ref, watch } from 'vue';
import { startScan } from '@/api/libraries.js';
import Dialog from '@/ui/Dialog.vue';

// Force scan: a scan that takes an empty folder as it is, where a normal one skips it in
// case its share isn't mounted. Says what that does before asking for it. `started` with
// the library's scan state once the server has queued it.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  // { id, name }
  library: { type: Object, required: true },
});

const emit = defineEmits(['started']);

const busy = ref(false);
const error = ref(null);

watch(open, (value) => {
  if (value) {
    error.value = null;
  }
});

async function force() {
  busy.value = true;
  error.value = null;
  try {
    const scan = await startScan(props.library.id, { force: true });
    // Before closing: the page forgets which library this was once it's closed.
    emit('started', scan);
    open.value = false;
  } catch (e) {
    error.value = e.message;
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <Dialog v-model:open="open" :title="`Force a scan of ${library.name}?`" action="Force scan" :busy="busy" :error="error" @action="force">
    <p class="text-body">
      A normal scan skips a library whose folder is empty, in case its share isn’t mounted. A forced scan takes the folder as it is: if
      it’s empty, every book in {{ library.name }} is marked missing and hidden. A book is forgotten after 7 days, with its reading
      progress, unless its file comes back.
    </p>
  </Dialog>
</template>
