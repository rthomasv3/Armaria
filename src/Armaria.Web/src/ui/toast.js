import { shallowReactive } from 'vue';

// Toasts: short confirmations of a finished action whose result isn't in view ("Password
// changed", "Cover changed"). Success only: errors stay under their field or in their
// dialog, where they can be acted on. The exceptions are failures with nowhere else to
// show: a reader change undone ("Couldn't save the bookmark") and a sign-out from the
// account menu that didn't reach the server. Shown by the one <Toaster> (in UiProvider).
//   toast('Metadata saved')
// A toast about something made on another page can link to it:
//   toast('Added “Dune” to Books', { to: '/books/12', label: 'View' })
export const toasts = shallowReactive([]);
let nextId = 0;

export function toast(message, { to = null, label = 'View' } = {}) {
  toasts.push({ id: ++nextId, message, to, label });
}

export function dismissToast(id) {
  const index = toasts.findIndex((t) => t.id === id);
  if (index >= 0) {
    toasts.splice(index, 1);
  }
}
