import { shallowReactive } from 'vue';

// The scrubber's page pictures for a comic: `want(index)` gives the page's Blob URL once
// it's here (reactive, so the
// scrubber's label shows it when it arrives) and otherwise asks for it. One is fetched at a
// time, always the latest wanted, so dragging fast through 300 pages asks for a few. The
// last 40 are kept.
//   getEngine()   the comic engine: thumbnail(index, cssWidth) -> Blob, pageSize(index)
const keep = 40;
// The scrubber shows them 10rem tall, at most 16rem wide.
const heightRem = 10;
const maxWidthRem = 16;

export function createThumbnails(getEngine) {
  const urls = shallowReactive(new Map());
  let wanted = null;
  let busy = false;
  let stopped = false;

  function add(index, url) {
    urls.set(index, url);
    while (urls.size > keep) {
      const [oldest, old] = urls.entries().next().value;
      urls.delete(oldest);
      if (old) {
        URL.revokeObjectURL(old);
      }
    }
  }

  async function pump() {
    if (busy) {
      return;
    }
    busy = true;
    try {
      while (!stopped && wanted !== null && !urls.has(wanted)) {
        const index = wanted;
        const engine = getEngine();
        const { width, height } = engine.pageSize(index);
        const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
        const cssWidth = Math.min(maxWidthRem, heightRem * (width && height ? width / height : 2 / 3)) * rem;
        let url = null;
        try {
          url = URL.createObjectURL(await engine.thumbnail(index, cssWidth));
        } catch {
          // Shown without a picture; not asked for again until it's let go.
        }
        if (stopped) {
          if (url) {
            URL.revokeObjectURL(url);
          }
          return;
        }
        add(index, url);
      }
    } finally {
      busy = false;
    }
  }

  return {
    // The page's URL, or null while it's on its way (or failed).
    want(index) {
      wanted = index;
      if (!urls.has(index)) {
        queueMicrotask(pump);
      }
      return urls.get(index) ?? null;
    },
    stop() {
      stopped = true;
      for (const url of urls.values()) {
        if (url) {
          URL.revokeObjectURL(url);
        }
      }
      urls.clear();
    },
  };
}
