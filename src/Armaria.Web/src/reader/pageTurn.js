// A turn that replaces what's on screen (a chapter turn in foliate, every PDF page turn), run
// inside a View Transition: the browser keeps a picture of the old page on screen while the
// engine lays out the new one without its own slide, then the picture slides out as the new
// page slides in, in the turn's direction (BookReader's CSS, `data-page-turn` on <html>).
// Swapped without moving when the page-turn animation is off; the CSS also swaps for reduced
// motion. Without View Transitions the move just happens.
//   slide     'left' | 'right' | 'up' | 'down': which way the old page leaves
//   animated  the page-turn animation setting
//   clip      the area the pages move within, as an inset() of the book's area
//   shift     how far they move, in CSS px
//   move      lays the new page out (no animation of its own); may be async
let turns = 0;

export async function slideTurn({ slide, animated, clip, shift, move }) {
  if (!document.startViewTransition) {
    return move();
  }
  const root = document.documentElement;
  const turnId = ++turns;
  root.dataset.pageTurn = animated ? slide : 'swap';
  root.style.setProperty('--page-turn-clip', clip);
  root.style.setProperty('--page-turn-shift', `${shift}px`);
  const transition = document.startViewTransition(move);
  // A quicker second turn ends this one early, which the browser reports by rejecting
  // `ready`; the move itself still happens, and `finished` below still resolves.
  transition.ready.catch(() => {});
  try {
    await transition.finished;
  } finally {
    // A quicker second turn may have started its own transition (ending this one): its
    // settings stay.
    if (turnId === turns) {
      delete root.dataset.pageTurn;
      root.style.removeProperty('--page-turn-clip');
      root.style.removeProperty('--page-turn-shift');
    }
  }
}
