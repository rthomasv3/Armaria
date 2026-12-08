// Layout shared by everything that shows book cards, so the loading skeletons line up
// exactly with the cards that replace them.

// A wrapping grid (library, series and author pages).
export const bookGridClasses =
  'grid grid-cols-[repeat(auto-fill,minmax(6.25rem,1fr))] gap-x-3.5 gap-y-8 md:grid-cols-[repeat(auto-fill,minmax(9.5rem,1fr))] md:gap-x-7 md:gap-y-9';

// A single sideways-scrolling row (Home).
export const bookRowClasses =
  'grid auto-cols-[7.25rem] grid-flow-col gap-5 overflow-x-auto scrollbar-none md:auto-cols-[9.5rem] md:gap-7';

// Covers come in a 2:3 slot; the art keeps its own shape inside it.
export const defaultCoverRatio = 2 / 3;

// Library cards (the Libraries page): two across on phones.
export const libraryGridClasses =
  'grid grid-cols-[repeat(auto-fill,minmax(9rem,1fr))] gap-x-6 gap-y-10 md:grid-cols-[repeat(auto-fill,minmax(16rem,1fr))] md:gap-x-10 md:gap-y-12';
