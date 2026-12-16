# foliate-js (vendored)

From https://github.com/johnfactotum/foliate-js (MIT, `LICENSE`), commit
`78914aef4466eb960965702401634c2cb348e9b1` (2026-05-01, "Use original hrefs for external
links and add isExternal in fb2.js (#129)"), the version tested before it was vendored.

foliate-js has no stable API, so it's pinned rather than installed: **don't update it
casually.** A new version is tried in a spike first, like this one was.

Only the modules the book reader reaches are copied (`view.js` and what it imports for
EPUB, MOBI and AZW3, plus the small CBZ / FB2 / search / TTS modules it imports lazily),
with `vendor/zip.js` and `vendor/fflate.js`. Left out: the demo reader, OPDS, the
dictionary and footnote helpers, tests, the build files, and `vendor/pdfjs`.

**The changes:**
- `pdf.js` is a stub. Upstream's wraps its own 13 MB pdf.js build; Armaria's PDF reader
  uses pdf.js from npm directly, so foliate-js never opens PDFs.
- `search.js` (Search in book): curly quotes and apostrophes match straight ones (a search
  typed on a phone, `don't`, finds a book's `don’t`), as pdf.js's find does; and an
  excerpt's context reaches into the text nodes around the match (upstream's stopped at the
  match's own node, so a match at the end of an `<em>` had nothing after it), and a match
  over several nodes keeps its middle ones (upstream sliced by the strings, not their
  indexes).
- `paginator.js`: an animated scroll stops once another scroll that moves starts
  (`#scrollId`; `animate` takes an `alive` check and resolves false when stopped), and a
  stopped snap or page turn skips what it would do next (moving to the adjacent section).
  Upstream let them run side by side: with the page-turn animation on, the snap after a tap
  at a chapter's edge went on writing the old page's offset for 300 ms over the chapter the
  turn had just loaded, landing pages into it (or into the previous one, going back).
- `paginator.js`: the paginator doesn't lay out a chapter that is still loading (`View`'s
  `loaded`, checked in `Paginator.render`). Upstream did, whenever the book area changed
  size or a layout attribute was set in that moment, as happens while a book opens: with
  the chapter's document there but its `<body>` not parsed yet, `columnize` threw
  ("Cannot destructure property 'style'"), about 1 open in 8. Nothing showed, since the
  chapter lays itself out for the size of the moment once it has loaded.
- `paginator.js`: only a touch that dragged the page is followed by a snap to the nearest
  page (`#onTouchEnd`). Upstream snapped after every touch, a tap included, on the next
  frame. A tap's click starts its page turn before that frame, and the snap then counted as
  a newer scroll and stopped the turn (see `#scrollId` above) whenever a page isn't a whole
  number of pixels wide, since the page's offset (1238.03) never equals the scroll position
  (1238): with the page-turn animation on, taps inside a chapter turned nothing at those
  widths (390 and 360 px phones, iPads held sideways). The snap after a tap also recorded
  what was on screen, which came out empty if the layout was changing in that same frame,
  and the next layout then went to the chapter's start.

Every other file is byte-for-byte upstream's.

foliate-js's own two dependencies come with it, minified as upstream ships them:
`vendor/zip.js` (zip.js by Gildas Lormeau, BSD 3-Clause) and `vendor/fflate.js` (fflate by
Arjun Barrett, MIT).
