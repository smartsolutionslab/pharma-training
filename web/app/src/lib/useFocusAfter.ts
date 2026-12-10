import { getCurrentScope, nextTick, onScopeDispose } from 'vue';

/** An element to focus: its id, or a function that finds it. */
export type FocusTarget = string | (() => HTMLElement | null | undefined);

const find = (target: FocusTarget) =>
  (typeof target === 'string' ? document.getElementById(target) : target()) ?? undefined;

/**
 * Moves the focus once the page has caught up with a change: the returned `focusAfter(targets, change?)` waits for the
 * change (a mutation, a query read again) if it is given, then for Vue to render, and focuses the first of the targets,
 * in order, that is on the page and not disabled. It resolves to the element it focused, or to none when no target was
 * there or the component has gone meanwhile. Use it where the element that had the focus goes away, so the focus does
 * not fall to the body.
 */
export function useFocusAfter() {
  let active = true;
  if (getCurrentScope() !== undefined) {
    onScopeDispose(() => {
      active = false;
    });
  }
  return async function focusAfter(
    targets: FocusTarget[],
    change?: Promise<unknown>,
  ): Promise<HTMLElement | undefined> {
    await change;
    await nextTick();
    if (!active) return undefined;
    const element = targets.map(find).find((each) => each !== undefined && !each.matches(':disabled'));
    element?.focus();
    return element;
  };
}
