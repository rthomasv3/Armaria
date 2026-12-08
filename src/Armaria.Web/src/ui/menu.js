import { inject, provide } from 'vue';
import {
  ContextMenuItem,
  ContextMenuLabel,
  ContextMenuSeparator,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
} from 'reka-ui';

// Reka has separate item components for dropdown and context menus. Our MenuItem,
// MenuSeparator and MenuLabel work in both: the menu tells them which kind they're in, so one list
// of items can serve a card's ⋮ menu and its right-click / long-press menu.

const menuKindKey = Symbol('menu-kind');

export function provideMenuKind(kind) {
  provide(menuKindKey, kind);
}

export function useMenuParts() {
  const kind = inject(menuKindKey, 'dropdown');
  return kind === 'context'
    ? { Item: ContextMenuItem, Separator: ContextMenuSeparator, Label: ContextMenuLabel }
    : { Item: DropdownMenuItem, Separator: DropdownMenuSeparator, Label: DropdownMenuLabel };
}

export const menuContentClasses =
  'z-50 min-w-48 rounded-card bg-popover p-1 text-on-surface shadow-lg ring-1 ring-popover-edge';

// The button that opened the last dropdown menu. A dialog opened from one of its items
// hands focus back to it on close (the item itself is gone by then), so keyboard users
// land where they were instead of at the top of the page.
let lastTrigger = null;

export function rememberMenuTrigger(element) {
  lastTrigger = element;
}

export function lastMenuTrigger() {
  return lastTrigger?.isConnected ? lastTrigger : null;
}
