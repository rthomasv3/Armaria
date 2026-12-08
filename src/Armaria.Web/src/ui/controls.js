// Classes shared by the controls, so every control of a size matches its neighbors.
// Heights and padding come from the control tokens (theme.css), which a fine
// pointer tightens.

export const controlHeight = {
  md: 'h-control-md',
  sm: 'h-control-sm',
};

export const controlPadding = {
  md: 'px-control-pad-md',
  sm: 'px-control-pad-sm',
};

// Square controls (icon buttons) take the height as their width too.
export const controlSquare = {
  md: 'size-control-md',
  sm: 'size-control-sm',
};

export const buttonVariants = {
  primary: 'bg-button text-on-button font-semibold hover:bg-button-hover',
  secondary: 'bg-control text-on-surface hover:bg-control-hover',
  ghost: 'bg-transparent text-on-frame-muted hover:bg-control hover:text-on-surface',
  // Destructive actions only (Remove library).
  danger: 'bg-danger-button text-on-button font-semibold hover:bg-danger-button-hover',
};

export function isSize(value) {
  return value === 'md' || value === 'sm';
}

export function isButtonVariant(value) {
  return value in buttonVariants;
}
