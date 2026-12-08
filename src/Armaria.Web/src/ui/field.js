import { computed, inject, nextTick, provide, useId } from 'vue';

// A <Field> tells the control inside it its id, what describes it and whether it's
// invalid, so the label, hint and error are wired up without passing ids around.

const fieldKey = Symbol('field');

export function provideField(props) {
  const id = useId();
  const hintId = `${id}-hint`;
  const errorId = `${id}-error`;
  const field = {
    id,
    hintId,
    errorId,
    invalid: computed(() => Boolean(props.error)),
    // An error replaces the hint (Field shows one or the other).
    describedBy: computed(() => (props.error ? errorId : props.hint ? hintId : undefined)),
  };
  provide(fieldKey, field);
  return field;
}

// For controls: the surrounding field, or null when used on their own.
export function useField() {
  return inject(fieldKey, null);
}

// After a failed save: focus the first field marked invalid in the open dialog (or the
// page), once the errors are drawn, so the keyboard lands where the fix is needed.
export async function focusFirstInvalid() {
  await nextTick();
  const scope = document.querySelector('[role=dialog]') ?? document;
  scope.querySelector('[aria-invalid="true"]')?.focus();
}
