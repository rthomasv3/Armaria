import { apiGet } from './client.js';

// The reader's dictionary: WordNet 3.1 on the server. GET with a word or a phrase of up to 3 words:
//   { word, entries: [{ headword, groups: [{ partOfSpeech, senses: [{ definition, examples }] }] }] }
// `word` is the selection as looked up; one entry per headword (the word first when it's
// one, then its base forms), none when nothing was found. 400 `invalid-word` for longer
// selections.
export function define(word) {
  return apiGet(`/api/dictionary/v1?word=${encodeURIComponent(word)}`);
}
