import { render, screen, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { defineComponent, h } from 'vue';
import DropdownMenu from './DropdownMenu.vue';
import DropdownMenuContent from './DropdownMenuContent.vue';
import DropdownMenuRadioGroup from './DropdownMenuRadioGroup.vue';
import DropdownMenuRadioItem from './DropdownMenuRadioItem.vue';
import DropdownMenuSub from './DropdownMenuSub.vue';
import DropdownMenuSubContent from './DropdownMenuSubContent.vue';
import DropdownMenuSubTrigger from './DropdownMenuSubTrigger.vue';
import DropdownMenuTrigger from './DropdownMenuTrigger.vue';

// A menu with a submenu, both inline, inside a region: as the user menu renders its language submenu in the header.
const Harness = defineComponent({
  render: () =>
    h('section', { 'aria-label': 'Around the menu' }, [
      h(DropdownMenu, null, () => [
        h(DropdownMenuTrigger, null, () => 'Open the menu'),
        h(DropdownMenuContent, { inline: true }, () => [
          h(DropdownMenuSub, null, () => [
            h(DropdownMenuSubTrigger, null, () => 'More'),
            h(DropdownMenuSubContent, { inline: true }, () => [
              h(DropdownMenuRadioGroup, { modelValue: 'first' }, () => [
                h(DropdownMenuRadioItem, { value: 'first' }, () => 'First'),
                h(DropdownMenuRadioItem, { value: 'second' }, () => 'Second'),
              ]),
            ]),
          ]),
        ]),
      ]),
    ]),
});

test('an inline submenu renders inside the element around its menu', async () => {
  const user = userEvent.setup();
  render(Harness);

  await user.click(screen.getByRole('button', { name: 'Open the menu' }));
  const more = await screen.findByRole('menuitem', { name: 'More' });
  more.focus();
  await user.keyboard('{ArrowRight}');

  const second = await screen.findByRole('menuitemradio', { name: 'Second' });
  const submenu = second.closest('[role="menu"]');
  expect(submenu).not.toBeNull();
  expect(submenu?.parentElement).not.toBe(document.body);
  const region = screen.getByRole('region', { name: 'Around the menu' });
  expect(region).toContainElement(second);
  expect(within(region).getByRole('menuitemradio', { name: 'First' })).toHaveAttribute('aria-checked', 'true');
});
