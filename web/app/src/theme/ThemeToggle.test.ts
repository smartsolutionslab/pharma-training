import { render, screen, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { setLanguage, t } from '@/i18n';
import ThemeToggle from './ThemeToggle.vue';

// jsdom has no matchMedia: the system's preference is this stand-in, which a test changes.
const system = { dark: false, listeners: new Set<() => void>() };

function systemPrefers(theme: 'light' | 'dark') {
  system.dark = theme === 'dark';
  system.listeners.forEach((listener) => {
    listener();
  });
}

beforeEach(() => {
  vi.stubGlobal('matchMedia', (query: string) => ({
    get matches() {
      return system.dark && query === '(prefers-color-scheme: dark)';
    },
    addEventListener: (_: string, listener: () => void) => system.listeners.add(listener),
    removeEventListener: (_: string, listener: () => void) => system.listeners.delete(listener),
  }));
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
  localStorage.clear();
  document.documentElement.removeAttribute('class');
  system.dark = false;
  system.listeners.clear();
});

const dark = () => document.documentElement.classList.contains('dark');
type ThemeKey = 'theme.light' | 'theme.dark' | 'theme.system';

// The toggle is one button whose name states the current choice, "Farbschema: Hell", in the language shown.
const current = (key: ThemeKey) => `${t('theme.label')}: ${t(key)}`;
const trigger = (key: ThemeKey) => screen.getByRole('button', { name: current(key) });

async function openMenu(user: ReturnType<typeof userEvent.setup>, key: ThemeKey) {
  await user.click(trigger(key));
  return screen.findByRole('menu', { name: t('theme.label') });
}

const option = (menu: HTMLElement, key: ThemeKey) => within(menu).getByRole('menuitemradio', { name: t(key) });

test('the toggle is one button named after the current choice', () => {
  render(ThemeToggle);

  expect(screen.getAllByRole('button')).toHaveLength(1);
  expect(screen.getByRole('button', { name: 'Farbschema: System' })).toBeInTheDocument();
  expect(screen.queryByRole('menu')).not.toBeInTheDocument();
});

test("with no choice stored the app follows the system's theme, also as it changes", () => {
  systemPrefers('dark');

  render(ThemeToggle);

  expect(trigger('theme.system')).toBeInTheDocument();
  expect(dark()).toBe(true);
  systemPrefers('light');
  expect(dark()).toBe(false);
});

test('the menu lists Hell, Dunkel and System, the current one checked', async () => {
  const user = userEvent.setup();
  render(ThemeToggle);

  const menu = await openMenu(user, 'theme.system');

  expect(within(menu).getAllByRole('menuitemradio')).toHaveLength(3);
  expect(option(menu, 'theme.light')).toHaveAttribute('aria-checked', 'false');
  expect(option(menu, 'theme.dark')).toHaveAttribute('aria-checked', 'false');
  expect(option(menu, 'theme.system')).toHaveAttribute('aria-checked', 'true');
});

test('a choice is shown at once, names the trigger and is remembered for the next visit', async () => {
  const user = userEvent.setup();
  const { unmount } = render(ThemeToggle);

  await user.click(option(await openMenu(user, 'theme.system'), 'theme.dark'));

  expect(dark()).toBe(true);
  expect(trigger('theme.dark')).toBeInTheDocument();
  expect(localStorage.getItem('theme')).toBe('dark');
  unmount();
  document.documentElement.removeAttribute('class');
  render(ThemeToggle);
  expect(trigger('theme.dark')).toBeInTheDocument();
  expect(dark()).toBe(true);
});

test('choosing System again forgets the choice', async () => {
  const user = userEvent.setup();
  render(ThemeToggle);
  await user.click(option(await openMenu(user, 'theme.system'), 'theme.dark'));
  expect(localStorage.getItem('theme')).toBe('dark');

  await user.click(option(await openMenu(user, 'theme.dark'), 'theme.system'));

  expect(dark()).toBe(false);
  expect(trigger('theme.system')).toBeInTheDocument();
  expect(localStorage.getItem('theme')).toBeNull();
});

test('with storage blocked the toggle still renders and switches the theme', async () => {
  const blocked = () => {
    throw new DOMException('Storage is blocked.', 'SecurityError');
  };
  vi.spyOn(Storage.prototype, 'getItem').mockImplementation(blocked);
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(blocked);
  const user = userEvent.setup();
  render(ThemeToggle);
  expect(trigger('theme.system')).toBeInTheDocument();

  await user.click(option(await openMenu(user, 'theme.system'), 'theme.dark'));

  expect(trigger('theme.dark')).toBeInTheDocument();
  expect(dark()).toBe(true);
});

test('the menu is operable from the keyboard', async () => {
  const user = userEvent.setup();
  render(ThemeToggle);
  trigger('theme.system').focus();

  // Enter opens the menu on its first item, Hell; ArrowDown moves to Dunkel, and Enter chooses it.
  await user.keyboard('{Enter}');
  const menu = await screen.findByRole('menu', { name: t('theme.label') });
  expect(option(menu, 'theme.light')).toHaveFocus();
  await user.keyboard('{ArrowDown}');
  expect(option(menu, 'theme.dark')).toHaveFocus();
  await user.keyboard('{Enter}');

  expect(dark()).toBe(true);
  expect(screen.queryByRole('menu')).not.toBeInTheDocument();
  expect(trigger('theme.dark')).toHaveFocus();
});

test('the toggle speaks German by default', async () => {
  const user = userEvent.setup();
  render(ThemeToggle);
  expect(screen.getByRole('button', { name: 'Farbschema: System' })).toBeInTheDocument();

  const menu = await openMenu(user, 'theme.system');

  expect(menu).toHaveAccessibleName('Farbschema');
  expect(
    within(menu)
      .getAllByRole('menuitemradio')
      .map((item) => item.textContent.trim()),
  ).toEqual(['Hell', 'Dunkel', 'System']);
});

test('the toggle follows a change of language while it is shown', async () => {
  const user = userEvent.setup();
  render(ThemeToggle);
  expect(screen.getByRole('button', { name: 'Farbschema: System' })).toBeInTheDocument();

  setLanguage('en-GB', { remember: false });

  await user.click(await screen.findByRole('button', { name: 'Theme: System' }));
  const menu = await screen.findByRole('menu', { name: 'Theme' });
  expect(
    within(menu)
      .getAllByRole('menuitemradio')
      .map((item) => item.textContent.trim()),
  ).toEqual(['Light', 'Dark', 'System']);
});
