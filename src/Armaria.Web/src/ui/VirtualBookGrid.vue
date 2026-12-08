<script setup>
import { computed, nextTick, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue';
import { RouterLink } from 'vue-router';
import { bookGridClasses } from './book.js';
import BookCardSkeleton from './BookCardSkeleton.vue';

// The book grid at any size. Its full height is known up front (from the total, or the
// groups' counts), so the scrollbar stands for the whole library, but only the rows
// near the screen exist; `need` asks for the books they show. It follows whatever
// scrolls it: the nearest scrolling ancestor, or the window.
//   total   how many books (grouped: rows across every group)
//   groups  null, or [{ key, title, count, to }] in order: each is a header and its books
//   books   by index, sparse: a missing book shows a skeleton card until it arrives
// The #card slot renders one book: { book, index, group }. Every card must be the same
// height (BookCard is); the first one measured stands for all.
const props = defineProps({
  total: { type: Number, required: true },
  groups: { type: Array, default: null },
  books: { type: Array, required: true },
  countLabel: { type: Function, default: (n) => `${n.toLocaleString()} ${n === 1 ? 'book' : 'books'}` },
});

// need: { start, end } (end exclusive) whenever the rows on screen change.
// ready: once the height is set, so a restored scroll position can be applied.
const emit = defineEmits(['need', 'ready']);

// Spacing between a group's header and its covers, and between groups (rem).
const headerGapRem = 1.25;
const groupGapRem = 3.5;

const root = ref(null);
const probeGrid = ref(null);
const probeHeader = ref(null);
const metrics = shallowRef(null);
const pieces = shallowRef([]);
let rem = 16;

// Columns, card height and gaps come from the real CSS (an invisible probe card in a
// grid with the same classes), so the breakpoints live in one place: book.js.
function measure() {
  const grid = probeGrid.value;
  if (!grid?.firstElementChild) {
    return;
  }
  rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
  const style = getComputedStyle(grid);
  const next = {
    columns: Math.max(1, style.gridTemplateColumns.split(' ').filter(Boolean).length),
    cardHeight: grid.firstElementChild.getBoundingClientRect().height,
    rowGap: parseFloat(style.rowGap) || 0,
    headerHeight: probeHeader.value?.getBoundingClientRect().height ?? 0,
    headerGap: headerGapRem * rem,
    groupGap: groupGapRem * rem,
  };
  const current = metrics.value;
  if (!current || Object.keys(next).some((key) => next[key] !== current[key])) {
    metrics.value = next;
  }
}

// Where every group's header and rows sit, in px from the top of the grid.
const layout = computed(() => {
  const m = metrics.value;
  if (!m) {
    return null;
  }
  const pitch = m.cardHeight + m.rowGap;
  const grouped = props.groups !== null;
  const list = grouped ? props.groups : [{ key: 'all', title: null, count: props.total }];
  const sections = [];
  let top = 0;
  let start = 0;
  list.forEach((group, i) => {
    if (i > 0) {
      top += m.groupGap;
    }
    const rowsTop = grouped ? top + m.headerHeight + m.headerGap : top;
    const rows = Math.ceil(group.count / m.columns);
    const bottom = rows > 0 ? rowsTop + rows * pitch - m.rowGap : grouped ? top + m.headerHeight : top;
    sections.push({ group, top, rowsTop, rows, start, bottom });
    top = bottom;
    start += group.count;
  });
  return { sections, height: top, pitch, columns: m.columns, headerHeight: m.headerHeight, grouped };
});

// The first section whose bottom is at or below y.
function firstSectionFrom(sections, y) {
  let low = 0;
  let high = sections.length - 1;
  while (low < high) {
    const mid = (low + high) >> 1;
    if (sections[mid].bottom < y) {
      low = mid + 1;
    } else {
      high = mid;
    }
  }
  return low;
}

let lastNeed = '';
let lastPieces = '';

// What's within a screen above and below the visible part: those headers and rows exist.
function update() {
  frame = 0;
  const l = layout.value;
  if (!l || !root.value) {
    return;
  }
  const viewTop = target ? target.getBoundingClientRect().top : 0;
  const screen = target ? target.clientHeight : window.innerHeight;
  const top = viewTop - root.value.getBoundingClientRect().top - screen;
  const bottom = top + screen * 3;
  const next = [];
  let needStart = Infinity;
  let needEnd = -Infinity;

  for (let i = firstSectionFrom(l.sections, top); i < l.sections.length; i++) {
    const s = l.sections[i];
    if (s.top > bottom) {
      break;
    }
    if (l.grouped && s.top + l.headerHeight >= top) {
      next.push({ kind: 'header', key: `h:${s.group.key}`, top: s.top, group: s.group });
    }
    const first = Math.max(0, Math.floor((top - s.rowsTop) / l.pitch));
    const last = Math.min(s.rows - 1, Math.floor((bottom - s.rowsTop) / l.pitch));
    for (let row = first; row <= last; row++) {
      const start = s.start + row * l.columns;
      const count = Math.min(l.columns, s.group.count - row * l.columns);
      next.push({ kind: 'row', key: `r:${s.group.key}:${row}`, top: s.rowsTop + row * l.pitch, start, count, group: s.group });
      needStart = Math.min(needStart, start);
      needEnd = Math.max(needEnd, start + count);
    }
  }

  const signature = next.map((piece) => `${piece.key}@${piece.top}`).join('|') + `#${l.columns}`;
  if (signature !== lastPieces) {
    lastPieces = signature;
    pieces.value = next;
  }
  const need = `${needStart}-${needEnd}`;
  if (needEnd > needStart && need !== lastNeed) {
    lastNeed = need;
    emit('need', { start: needStart, end: needEnd });
  }
}

let frame = 0;
function schedule() {
  if (!frame) {
    frame = requestAnimationFrame(update);
  }
}

const remOf = (px) => `${px / rem}rem`;

// The scrolling ancestor (null: the window). It can change with the window's width
// (the app shell scrolls its content area on wide screens, the page on phones).
let target = undefined;

function findScroller() {
  for (let node = root.value?.parentElement; node; node = node.parentElement) {
    const overflow = getComputedStyle(node).overflowY;
    if (overflow === 'auto' || overflow === 'scroll') {
      return node;
    }
  }
  return null;
}

function bindScroll() {
  const next = findScroller();
  if (next !== target) {
    (target ?? window).removeEventListener('scroll', schedule);
    target = next;
    (target ?? window).addEventListener('scroll', schedule, { passive: true });
  }
}

function resized() {
  bindScroll();
  schedule();
}

let resizeObserver = null;
onMounted(() => {
  measure();
  bindScroll();
  update();
  window.addEventListener('resize', resized, { passive: true });
  // The width changes without a window resize when the sidebar collapses.
  resizeObserver = new ResizeObserver(() => {
    measure();
    schedule();
  });
  resizeObserver.observe(root.value);
  resizeObserver.observe(probeGrid.value);
  document.fonts?.ready.then(() => {
    measure();
    schedule();
  });
});

onBeforeUnmount(() => {
  (target ?? window).removeEventListener('scroll', schedule);
  window.removeEventListener('resize', resized);
  resizeObserver?.disconnect();
  if (frame) {
    cancelAnimationFrame(frame);
  }
});

let readySent = false;
watch(
  layout,
  async () => {
    lastPieces = '';
    lastNeed = '';
    update();
    if (layout.value && !readySent) {
      readySent = true;
      await nextTick();
      emit('ready');
    }
  },
  { flush: 'post' },
);
</script>

<template>
  <div ref="root" class="relative" :style="{ height: remOf(layout?.height ?? 0) }">
    <!-- Measured, never seen: one card in the grid's own classes, and a header. -->
    <div class="pointer-events-none invisible absolute inset-x-0 top-0" aria-hidden="true">
      <div ref="probeGrid" :class="bookGridClasses"><BookCardSkeleton /></div>
      <div ref="probeHeader" class="flex items-baseline gap-x-3">
        <h2 class="ellipsis text-heading">Group</h2>
        <span class="shrink-0 text-secondary">1 book</span>
      </div>
    </div>

    <template v-for="piece in pieces" :key="piece.key">
      <div v-if="piece.kind === 'header'" class="absolute inset-x-0 flex items-baseline gap-x-3" :style="{ top: remOf(piece.top) }">
        <h2 class="min-w-0 ellipsis text-heading">
          <RouterLink
            v-if="piece.group.to"
            :to="piece.group.to"
            class="decoration-[0.06em] underline-offset-[0.18em] pointer-fine:hover:underline"
          >
            {{ piece.group.title }}
          </RouterLink>
          <template v-else>{{ piece.group.title }}</template>
        </h2>
        <span class="shrink-0 text-secondary">{{ countLabel(piece.group.count) }}</span>
      </div>

      <div v-else :class="bookGridClasses" class="absolute inset-x-0" :style="{ top: remOf(piece.top) }">
        <template v-for="i in piece.count" :key="piece.start + i - 1">
          <slot v-if="books[piece.start + i - 1]" name="card" :book="books[piece.start + i - 1]" :index="piece.start + i - 1" :group="piece.group" />
          <BookCardSkeleton v-else />
        </template>
      </div>
    </template>
  </div>
</template>
