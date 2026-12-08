<script setup>
import { computed } from 'vue';
import { useBookActionsStore } from '@/stores/bookActions.js';
import { toast } from '@/ui/toast.js';
import ChangeCoverDialog from './ChangeCoverDialog.vue';
import EditMetadataDialog from './EditMetadataDialog.vue';
import IdentifyDialog from './IdentifyDialog.vue';
import MarkUnreadDialog from './MarkUnreadDialog.vue';
import RefreshDialog from './RefreshDialog.vue';

// The open book dialog, if any (see stores/bookActions.js). Mounted once, in the app shell.
const actions = useBookActionsStore();

const dialogs = { edit: EditMetadataDialog, identify: IdentifyDialog, cover: ChangeCoverDialog, refresh: RefreshDialog, unread: MarkUnreadDialog };
const current = computed(() => (actions.dialog ? dialogs[actions.dialog.kind] : null));

// What each dialog's save is called in its toast, shown once the dialog closes after
// saving (the change may not be in view; cards update through live-updates hints).
const done = { edit: 'Metadata saved', identify: 'Book identified', cover: 'Cover changed', refresh: 'Metadata refreshed', unread: 'Marked as unread' };
let savedKind = null;

// Mark as unread saves no book (its pages update through a progress hint).
function saved(book) {
  savedKind = actions.dialog?.kind ?? savedKind;
  if (book) {
    actions.saved(book);
  }
}

const open = computed({
  get: () => actions.dialog !== null,
  set: (value) => {
    if (!value) {
      actions.close();
      if (savedKind) {
        toast(done[savedKind]);
        savedKind = null;
      }
    }
  },
});
</script>

<template>
  <component
    :is="current"
    v-if="current"
    :key="`${actions.dialog.kind}-${actions.dialog.bookId}`"
    v-model:open="open"
    :book-id="actions.dialog.bookId"
    :edition-id="actions.dialog.editionId"
    @saved="saved"
  />
</template>
