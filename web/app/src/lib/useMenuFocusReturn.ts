import { type ComponentPublicInstance, useTemplateRef } from 'vue';

/**
 * Gives focus back to a menu's trigger as the menu closes. reka-ui does it a task later, so a key pressed at once
 * would land on the page; pass the returned function as the menu content's `@close-auto-focus`, and name the trigger
 * with `ref="<name>"`. Unlike reka-ui, it also returns focus after an interaction outside the menu (a right-click
 * on the page): every menu that uses it is modal, so that only happens for a right-click, and the trigger is the
 * better place for focus then too.
 */
export function useMenuFocusReturn(name: string): (event: Event) => void {
  const trigger = useTemplateRef<ComponentPublicInstance | HTMLElement>(name);
  return (event) => {
    const element = trigger.value instanceof HTMLElement ? trigger.value : trigger.value?.$el;
    if (element instanceof HTMLElement) {
      event.preventDefault();
      element.focus();
    }
  };
}
