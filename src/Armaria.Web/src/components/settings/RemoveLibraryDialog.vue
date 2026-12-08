<script setup>
import { computed, ref, watch } from 'vue';
import { deleteLibrary } from '@/api/libraries.js';
import Dialog from '@/ui/Dialog.vue';

// Remove library: says exactly what goes (its books, everyone's progress and edits) and
// what stays (the files). The action is red. `removed` once the server has done it.
const open = defineModel('open', { type: Boolean, default: false });

const props = defineProps({
  // { id, name, rootPath, bookCount }
  library: { type: Object, required: true },
});

const emit = defineEmits(['removed']);

const busy = ref(false);
const error = ref(null);

watch(open, (value) => {
  if (value) {
    error.value = null;
  }
});

const books = computed(() => `${props.library.bookCount.toLocaleString()} ${props.library.bookCount === 1 ? 'book' : 'books'}`);

async function remove() {
  busy.value = true;
  error.value = null;
  try {
    await deleteLibrary(props.library.id);
    open.value = false;
    emit('removed');
  } catch (e) {
    error.value = e.message;
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <Dialog v-model:open="open" :title="`Remove ${library.name}?`" action="Remove library" danger :busy="busy" :error="error" @action="remove">
    <p v-if="library.bookCount > 0" class="text-body">
      Armaria will forget this library’s {{ books }}, including everyone’s reading progress and any metadata edits. The files in
      {{ library.rootPath }} stay on disk. Adding the folder again scans the books back in, without the progress or edits.
    </p>
    <p v-else class="text-body">Armaria will forget this library. The files in {{ library.rootPath }} stay on disk.</p>
  </Dialog>
</template>
