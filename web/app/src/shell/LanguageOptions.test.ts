import { render, screen, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { defineComponent, h } from 'vue';
import { DropdownMenu, DropdownMenuContent, DropdownMenuTrigger } from '@/components/ui/dropdown-menu';
import { t } from '@/i18n';
import LanguageOptions from './LanguageOptions.vue';

// The language choices as the user menu and the public header show them: radio items in a menu, here one of the test's.
const Harness = defineComponent({
  render: () =>
    h(DropdownMenu, null, () => [
      h(DropdownMenuTrigger, null, () => 'Choose a language'),
      h(DropdownMenuContent, { inline: true }, () => h(LanguageOptions)),
    ]),
});

async function openMenu(user: ReturnType<typeof userEvent.setup>) {
  await user.click(screen.getByRole('button', { name: 'Choose a language' }));
  return screen.findByRole('menu');
}

const option = (menu: HTMLElement, key: 'language.de' | 'language.en') =>
  within(menu).getByRole('menuitemradio', { name: t(key) });

test('each language is offered in its own words with its own lang, the current one checked', async () => {
  const user = userEvent.setup();
  render(Harness);

  const menu = await openMenu(user);

  expect(within(menu).getAllByRole('menuitemradio')).toHaveLength(2);
  expect(option(menu, 'language.de')).toHaveTextContent('Deutsch');
  expect(option(menu, 'language.en')).toHaveTextContent('English');
  // Screen readers pronounce each name in its own language.
  expect(option(menu, 'language.de')).toHaveAttribute('lang', expect.stringMatching(/^de(-|$)/));
  expect(option(menu, 'language.en')).toHaveAttribute('lang', expect.stringMatching(/^en(-|$)/));
  expect(option(menu, 'language.de')).toHaveAttribute('aria-checked', 'true');
  expect(option(menu, 'language.en')).toHaveAttribute('aria-checked', 'false');
});

test('choosing English switches the app at once and remembers it', async () => {
  const user = userEvent.setup();
  render(Harness);

  await user.click(option(await openMenu(user), 'language.en'));

  expect(document.documentElement.lang).toBe('en-GB');
  expect(localStorage.getItem('language')).toBe('en-GB');
  const menu = await openMenu(user);
  expect(option(menu, 'language.en')).toHaveAttribute('aria-checked', 'true');
  expect(option(menu, 'language.de')).toHaveAttribute('aria-checked', 'false');
});

test('choosing Deutsch again switches back', async () => {
  const user = userEvent.setup();
  render(Harness);
  await user.click(option(await openMenu(user), 'language.en'));
  expect(document.documentElement.lang).toBe('en-GB');

  await user.click(option(await openMenu(user), 'language.de'));

  expect(document.documentElement.lang).toBe('de-DE');
  expect(localStorage.getItem('language')).toBe('de-DE');
  expect(option(await openMenu(user), 'language.de')).toHaveAttribute('aria-checked', 'true');
});
