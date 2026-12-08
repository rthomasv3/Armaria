// A book grid's view (filter, sort, group) and the URL query that holds it, so Back and
// refresh return to the same view. Defaults are left out of the URL.
//
// A context says what the grid is of (makeContext): a series scope offers the series
// order and sorts by it by default; an author page groups by series by default.

export const sorts = ['title', 'author', 'published', 'added', 'read', 'series'];
export const groupings = ['none', 'series', 'author', 'genre'];

export const sortLabels = {
  title: 'Title',
  author: 'Author',
  published: 'Published',
  added: 'Date added',
  read: 'Last read',
  series: 'Series order',
  name: 'Series name',
};

export const groupLabels = { none: 'None', series: 'Series', author: 'Author', genre: 'Genre' };

// What each direction means for a sort, for the order control's label.
export const orderLabels = {
  title: { asc: 'A to Z', desc: 'Z to A' },
  author: { asc: 'A to Z', desc: 'Z to A' },
  published: { asc: 'Oldest first', desc: 'Newest first' },
  added: { asc: 'Oldest first', desc: 'Newest first' },
  // Books never read come last either way.
  read: { asc: 'Longest ago first', desc: 'Most recent first' },
  series: { asc: 'First to last', desc: 'Last to first' },
  name: { asc: 'A to Z', desc: 'Z to A' },
};

//   seriesScope   the grid is one series: its order always exists and is the default
//   defaultGroup  the grouping when the URL has none
//   groupings     the groupings offered (an author page doesn't group by author); with
//                 only one, the toolbar has no Group control
//   sortList      the sorts offered, and fixedSort the default (a Comics library's series
//                 tiles: Series name, Date added, Last read)
export function makeContext({ seriesScope = false, defaultGroup = 'none', groups = groupings, sortList = sorts, fixedSort = null } = {}) {
  return { seriesScope, defaultGroup, groupings: groups, sorts: sortList, fixedSort };
}

export const libraryContext = makeContext();

// A Comics library's grid: series tiles, never grouped.
export const comicsContext = makeContext({ groups: ['none'], sortList: ['name', 'added', 'read'], fixedSort: 'name' });

// The series order exists grouped by series, or within one series.
export function hasSeriesOrder(group, context) {
  return context.seriesScope || group === 'series';
}

export function sortOptions(group, context) {
  return context.sorts.filter((sort) => sort !== 'series' || hasSeriesOrder(group, context)).map((value) => ({ value, label: sortLabels[value] }));
}

export function defaultSort(group, context) {
  if (context.fixedSort) {
    return context.fixedSort;
  }
  return hasSeriesOrder(group, context) ? 'series' : 'title';
}

// Newest first is what anyone wants from "Date added".
export function defaultOrder(sort) {
  return sort === 'added' || sort === 'read' ? 'desc' : 'asc';
}

function text(value) {
  return typeof value === 'string' && value.trim() ? value : null;
}

export function viewFromQuery(query, context) {
  const group = context.groupings.includes(query.group) ? query.group : context.defaultGroup;
  let sort = context.sorts.includes(query.sort) ? query.sort : defaultSort(group, context);
  if (sort === 'series' && !hasSeriesOrder(group, context)) {
    sort = 'title';
  }
  const order = query.order === 'asc' || query.order === 'desc' ? query.order : defaultOrder(sort);
  return { q: text(query.q), genre: text(query.genre), tag: text(query.tag), sort, order, group };
}

export function queryFromView(view, context) {
  const query = {};
  if (view.q) query.q = view.q;
  if (view.genre) query.genre = view.genre;
  if (view.tag) query.tag = view.tag;
  if (view.group !== context.defaultGroup) query.group = view.group;
  if (view.sort !== defaultSort(view.group, context)) query.sort = view.sort;
  if (view.order !== defaultOrder(view.sort)) query.order = view.order;
  return query;
}

// A change to the view: a new group starts from its own default sort, and a new sort
// from its own default direction.
export function changeView(view, changes, context) {
  const next = { ...view, ...changes };
  if ('group' in changes && !('sort' in changes)) {
    next.sort = defaultSort(next.group, context);
  }
  if (('sort' in changes || 'group' in changes) && !('order' in changes)) {
    next.order = defaultOrder(next.sort);
  }
  if (next.sort === 'series' && !hasSeriesOrder(next.group, context)) {
    next.sort = 'title';
  }
  return next;
}

export function isFiltered(view) {
  return Boolean(view.q || view.genre || view.tag);
}

// SQLite's lower() folds ASCII only, and the server's series group keys come from it.
export function groupKeyOf(name) {
  return name.replace(/[A-Z]/g, (c) => c.toLowerCase());
}
