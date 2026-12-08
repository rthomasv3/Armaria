import { onBeforeUnmount, onMounted } from 'vue';
import { useLiveStore } from '@/stores/live.js';

// Calls onHint with each live-updates hint (stores/live.js) while the component is
// mounted.
export function useLiveHints(onHint) {
  const live = useLiveStore();
  let stop = null;
  onMounted(() => {
    stop = live.subscribe(onHint);
  });
  onBeforeUnmount(() => stop?.());
}

// True when a books hint's list (added, updated or removed) names one of these ids.
export function names(list, ids) {
  const wanted = new Set([...ids].map(String));
  return (list ?? []).some((id) => wanted.has(String(id)));
}
