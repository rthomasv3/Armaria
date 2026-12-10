// What pages keep in memory so that going back to them draws at once (book listings, Home's
// rows). It was fetched for whoever was signed in, as they could see it then, so it's
// forgotten when the signed-in user changes and when what they can see may have changed (a
// library added, edited or removed, or their own libraries: App.vue). A page on screen at
// the time fetches again by itself; this is for the ones that aren't.
//   keeps(forget)   called once by whatever keeps something: `forget` empties it
//   forgetKept()    empties them all
const forgetters = new Set();

export function keeps(forget) {
  forgetters.add(forget);
}

export function forgetKept() {
  for (const forget of forgetters) {
    forget();
  }
}
