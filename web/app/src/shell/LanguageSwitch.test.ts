import { render, screen, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { t } from '@/i18n';
import LanguageSwitch from './LanguageSwitch.vue';

// The public header's language switch: one button naming the current language, which opens a menu of the languages.
type LanguageKey = 'language.de' | 'language.en';
const trigger = (key: LanguageKey) => screen.getByRole('button', { name: `${t('language.label')}: ${t(key)}` });

async function openMenu(user: ReturnType<typeof userEvent.setup>, key: LanguageKey = 'language.de') {
  await user.click(trigger(key));
  return screen.findByRole('menu', { name: t('language.label') });
}

const option = (menu: HTMLElement, key: LanguageKey) => within(menu).getByRole('menuitemradio', { name: t(key) });

test('the switch is one button named after the current language', () => {
  render(LanguageSwitch);

  expect(screen.getAllByRole('button')).toHaveLength(1);
  const button = screen.getByRole('button', { name: 'Sprache: Deutsch' });
  expect(button).toHaveTextContent('Deutsch');
  expect(screen.queryByRole('group')).not.toBeInTheDocument();
  expect(screen.queryByRole('menu')).not.toBeInTheDocument();
});

test('the menu offers each language in its own words with its own lang, the current one checked', async () => {
  const user = userEvent.setup();
  render(LanguageSwitch);

  const menu = await openMenu(user);

  expect(menu).toHaveAccessibleName('Sprache');
  expect(within(menu).getAllByRole('menuitemradio')).toHaveLength(2);
  expect(option(menu, 'language.de')).toHaveTextContent('Deutsch');
  expect(option(menu, 'language.en')).toHaveTextContent('English');
  expect(option(menu, 'language.de')).toHaveAttribute('lang', expect.stringMatching(/^de(-|$)/));
  expect(option(menu, 'language.en')).toHaveAttribute('lang', expect.stringMatching(/^en(-|$)/));
  expect(option(menu, 'language.de')).toHaveAttribute('aria-checked', 'true');
  expect(option(menu, 'language.en')).toHaveAttribute('aria-checked', 'false');
});

test('choosing English switches the app at once, names the trigger and remembers it', async () => {
  const user = userEvent.setup();
  render(LanguageSwitch);

  await user.click(option(await openMenu(user), 'language.en'));

  expect(await screen.findByRole('button', { name: 'Language: English' })).toHaveTextContent('English');
  expect(document.documentElement.lang).toBe('en-GB');
  expect(localStorage.getItem('language')).toBe('en-GB');
});

test('the menu is operable from the keyboard', async () => {
  const user = userEvent.setup();
  render(LanguageSwitch);
  trigger('language.de').focus();

  // Enter opens the menu on its first language, Deutsch; ArrowDown moves to English, and Enter chooses it.
  await user.keyboard('{Enter}');
  const menu = await screen.findByRole('menu', { name: t('language.label') });
  expect(option(menu, 'language.de')).toHaveFocus();
  await user.keyboard('{ArrowDown}');
  expect(option(menu, 'language.en')).toHaveFocus();
  await user.keyboard('{Enter}');

  expect(screen.queryByRole('menu')).not.toBeInTheDocument();
  expect(await screen.findByRole('button', { name: 'Language: English' })).toHaveFocus();
  expect(document.documentElement.lang).toBe('en-GB');
});
