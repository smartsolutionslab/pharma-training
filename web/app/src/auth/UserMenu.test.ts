import { render, screen, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { expect, test, vi } from 'vitest';
import { computed } from 'vue';
import { t } from '@/i18n';
import UserMenu from './UserMenu.vue';

// The name is the host's answer to /me; here it is the test's.
const me = vi.hoisted(() => ({ name: undefined as string | undefined }));
vi.mock('@/api/useCurrentUser', () => ({ useCurrentUser: () => computed(() => me.name) }));

const signoutRedirect = vi.hoisted(() => vi.fn(() => Promise.resolve()));
vi.mock('@/auth/useAuth', () => ({ useAuth: () => ({ signoutRedirect }) }));

type User = ReturnType<typeof userEvent.setup>;

// The header's user menu: one button, the user's initials and name, named "Angemeldet als developer".
const trigger = (name = 'developer') => screen.getByRole('button', { name: t('auth.signedInAs', { name }) });

async function openMenu(user: User, name = 'developer') {
  await user.click(trigger(name));
  return screen.findByRole('menu', { name: t('auth.signedInAs', { name }) });
}

// The language submenu's trigger names the current language: "Sprache: Deutsch".
const languageItem = (menu: HTMLElement, key: 'language.de' | 'language.en') =>
  within(menu).getByRole('menuitem', { name: `${t('language.label')}: ${t(key)}` });

/** Opens the language submenu from the keyboard, as reka-ui's menus open a submenu. */
async function openLanguages(user: User, menu: HTMLElement, key: 'language.de' | 'language.en' = 'language.de') {
  languageItem(menu, key).focus();
  await user.keyboard('{ArrowRight}');
  return screen.findByRole('menu', { name: t('language.label') });
}

const language = (submenu: HTMLElement, key: 'language.de' | 'language.en') =>
  within(submenu).getByRole('menuitemradio', { name: t(key) });

test("the trigger shows the user's initials and name, and is named after the signed-in user", () => {
  me.name = 'developer';
  render(UserMenu);

  const button = trigger();
  expect(screen.getAllByRole('button')).toEqual([button]);
  expect(button).toHaveTextContent('developer');
  expect(button).toHaveTextContent('D');
});

test('until /me answers the trigger is named only that someone is signed in', () => {
  me.name = undefined;
  render(UserMenu);

  expect(screen.getByRole('button', { name: t('auth.signedIn') })).toBeInTheDocument();
  expect(screen.queryByText(/developer/)).not.toBeInTheDocument();
});

test('the menu names the user and offers the language and Abmelden', async () => {
  const user = userEvent.setup();
  me.name = 'developer';
  render(UserMenu);

  const menu = await openMenu(user);

  expect(within(menu).getByText(t('auth.signedInAs', { name: 'developer' }))).toBeInTheDocument();
  expect(languageItem(menu, 'language.de')).toBeInTheDocument();
  expect(within(menu).getByRole('menuitem', { name: t('auth.signOut') })).toBeInTheDocument();
});

test('Abmelden signs the user out at the identity provider', async () => {
  const user = userEvent.setup();
  me.name = 'developer';
  signoutRedirect.mockClear();
  render(UserMenu);

  await user.click(within(await openMenu(user)).getByRole('menuitem', { name: t('auth.signOut') }));

  expect(signoutRedirect).toHaveBeenCalledOnce();
});

test('the language submenu offers each language in its own words with its own lang, the current one checked', async () => {
  const user = userEvent.setup();
  me.name = 'developer';
  render(UserMenu);

  const submenu = await openLanguages(user, await openMenu(user));

  expect(within(submenu).getAllByRole('menuitemradio')).toHaveLength(2);
  expect(language(submenu, 'language.de')).toHaveTextContent('Deutsch');
  expect(language(submenu, 'language.en')).toHaveTextContent('English');
  // Screen readers pronounce each name in its own language.
  expect(language(submenu, 'language.de')).toHaveAttribute('lang', expect.stringMatching(/^de(-|$)/));
  expect(language(submenu, 'language.en')).toHaveAttribute('lang', expect.stringMatching(/^en(-|$)/));
  expect(language(submenu, 'language.de')).toHaveAttribute('aria-checked', 'true');
  expect(language(submenu, 'language.en')).toHaveAttribute('aria-checked', 'false');
});

test('choosing English from the user menu shows the app in English at once and remembers it', async () => {
  const user = userEvent.setup();
  me.name = 'developer';
  render(UserMenu);

  await user.click(language(await openLanguages(user, await openMenu(user)), 'language.en'));

  await user.click(await screen.findByRole('button', { name: 'Signed in as developer' }));
  const menu = await screen.findByRole('menu', { name: 'Signed in as developer' });
  expect(within(menu).getByRole('menuitem', { name: 'Sign out' })).toBeInTheDocument();
  expect(within(menu).getByRole('menuitem', { name: 'Language: English' })).toBeInTheDocument();
  expect(within(menu).queryByRole('menuitem', { name: 'Abmelden' })).not.toBeInTheDocument();
  expect(document.documentElement.lang).toBe('en-GB');
  expect(localStorage.getItem('language')).toBe('en-GB');
});

test('the chosen language holds when the menu is shown again', async () => {
  const user = userEvent.setup();
  me.name = 'developer';
  const { unmount } = render(UserMenu);
  await user.click(language(await openLanguages(user, await openMenu(user)), 'language.en'));
  await screen.findByRole('button', { name: 'Signed in as developer' });

  unmount();
  render(UserMenu);

  expect(screen.getByRole('button', { name: 'Signed in as developer' })).toBeInTheDocument();
  const submenu = await openLanguages(user, await openMenu(user), 'language.en');
  expect(language(submenu, 'language.en')).toHaveAttribute('aria-checked', 'true');
});

test('the menu is operable from the keyboard', async () => {
  const user = userEvent.setup();
  me.name = 'developer';
  render(UserMenu);
  trigger().focus();

  await user.keyboard('{Enter}');
  const menu = await screen.findByRole('menu', { name: t('auth.signedInAs', { name: 'developer' }) });
  expect(menu).toContainElement(document.activeElement as HTMLElement);

  await user.keyboard('{Escape}');

  expect(screen.queryByRole('menu')).not.toBeInTheDocument();
  expect(trigger()).toHaveFocus();
});

test('the user menu speaks German by default', async () => {
  const user = userEvent.setup();
  me.name = 'developer';
  render(UserMenu);

  await user.click(screen.getByRole('button', { name: 'Angemeldet als developer' }));

  const menu = await screen.findByRole('menu', { name: 'Angemeldet als developer' });
  expect(within(menu).getByRole('menuitem', { name: 'Sprache: Deutsch' })).toBeInTheDocument();
  expect(within(menu).getByRole('menuitem', { name: 'Abmelden' })).toBeInTheDocument();
});
