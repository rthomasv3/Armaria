import { computed, ref, shallowRef } from 'vue';
import { reportError } from '@/errorReports.js';

// Search in book: the state the
// reader's search panel and search strip share, over the engine adapter's search
// (reader/foliateBook.js, reader/pdfBook.js). It lasts while the reader is open.
//   run(text)   searches (from 2 characters; shorter clears the results); a new one stops
//               the one running. It runs to the end whether the panel is open or not.
//   end()       the search is over: results and tints go, the field empties
//   current     the result jumped to (an index into results), -1 before one is chosen
//   position    the strip's text: "3 of 42", or the count before one is chosen
// Up to `limit` results; past it the search stops and says so.
export const searchLimit = 1000;
export const minQuery = 2;

export function createBookSearch(getEngine) {
  const query = ref('');
  // The query the results are for.
  const searched = ref('');
  const results = shallowRef([]);
  const running = ref(false);
  const progress = ref(0);
  const finished = ref(false);
  const limited = ref(false);
  const textless = ref(false);
  const current = ref(-1);
  let iterator = null;

  function reset() {
    searched.value = '';
    results.value = [];
    progress.value = 0;
    finished.value = false;
    limited.value = false;
    textless.value = false;
    current.value = -1;
  }

  function stop() {
    const it = iterator;
    iterator = null;
    running.value = false;
    it?.return().catch(() => {});
  }

  async function run(text) {
    stop();
    const engine = getEngine();
    const q = text.trim();
    reset();
    if (!engine || q.length < minQuery) {
      engine?.clearSearch();
      return;
    }
    searched.value = q;
    running.value = true;
    const it = engine.search(q, { limit: searchLimit });
    iterator = it;
    try {
      for await (const step of it) {
        if (iterator !== it) {
          return;
        }
        if (step.results) {
          results.value = results.value.concat(step.results);
        } else if (step.done) {
          finished.value = true;
          limited.value = step.limited;
          textless.value = step.textless;
        } else {
          progress.value = step.progress;
        }
      }
    } catch (error) {
      console.error('Search failed', error);
      reportError(error, 'Search in the book failed');
    } finally {
      if (iterator === it) {
        iterator = null;
        running.value = false;
      }
    }
  }

  function end() {
    stop();
    getEngine()?.clearSearch();
    query.value = '';
    reset();
  }

  // "3 of 42", "3 of 40+" while it runs, "3 of 1,000+" at the limit; before a result is
  // chosen, the count: "42 results", "1 result", "40+ results".
  const position = computed(() => {
    const count = results.value.length;
    const total = count.toLocaleString();
    const more = running.value || limited.value ? '+' : '';
    if (current.value < 0) {
      return count === 1 && !more ? '1 result' : `${total}${more} results`;
    }
    return `${(current.value + 1).toLocaleString()} of ${total}${more}`;
  });

  // The line under the field once the search is done.
  const summary = computed(() => {
    if (!finished.value) {
      return null;
    }
    const count = results.value.length;
    if (limited.value) {
      return `${count.toLocaleString()}+ results`;
    }
    return count === 1 ? '1 result' : count ? `${count.toLocaleString()} results` : 'No results';
  });

  return {
    query,
    searched,
    results,
    running,
    progress,
    finished,
    limited,
    textless,
    current,
    position,
    summary,
    run,
    end,
  };
}
