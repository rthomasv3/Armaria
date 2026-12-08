// Shared by the book page and the book dialogs.

// Contributor roles as MARC relator codes. `roleOptions` is the curated list offered when
// editing; `roleNames` also names codes that files bring in, for display (Standard Ebooks
// credits its whole production team: transcribers, proofreaders, the type designer...).
export const roleOptions = [
  { value: 'aut', label: 'Author' },
  { value: 'ill', label: 'Illustrator' },
  { value: 'art', label: 'Artist' },
  { value: 'pnc', label: 'Penciller' },
  { value: 'ink', label: 'Inker' },
  { value: 'clr', label: 'Colorist' },
  { value: 'ltr', label: 'Letterer' },
  { value: 'cov', label: 'Cover Artist' },
  { value: 'trl', label: 'Translator' },
  { value: 'edt', label: 'Editor' },
  { value: 'ctb', label: 'Contributor' },
];

export const roleNames = {
  ...Object.fromEntries(roleOptions.map((o) => [o.value, o.label])),
  nrt: 'Narrator',
  aui: 'Introduction',
  aft: 'Afterword',
  abr: 'Abridger',
  adp: 'Adapter',
  ann: 'Annotator',
  bkp: 'Book Producer',
  blw: 'Blurb Writer',
  cmm: 'Commentator',
  com: 'Compiler',
  ctg: 'Cartographer',
  dsr: 'Designer',
  dte: 'Dedicatee',
  dto: 'Dedicator',
  mrk: 'Markup Editor',
  pbl: 'Publisher',
  pfr: 'Proofreader',
  pht: 'Photographer',
  trc: 'Transcriber',
  tyd: 'Type Designer',
  tyg: 'Typographer',
  wam: 'Writer of Accompanying Material',
  wat: 'Writer of Added Text',
  wfw: 'Writer of Foreword',
  win: 'Writer of Introduction',
  wpr: 'Writer of Preface',
};

// An edition switcher's options: each edition's name, with publisher and year when two
// share a name ("Standard (Penguin, 2001)").
export function editionOptions(editions) {
  return editions.map((e) => {
    const twin = editions.some((other) => other !== e && other.name === e.name);
    const extra = twin ? [e.publisher, e.publishedYear].filter(Boolean).join(', ') : '';
    return { value: String(e.id), label: extra ? `${e.name} (${extra})` : e.name };
  });
}

// Whether Refresh has anything to fetch for this edition: an ISBN or an Identify match.
export function canRefresh(edition) {
  return Boolean(edition?.isbn || edition?.openLibraryKey);
}
