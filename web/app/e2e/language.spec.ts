import { expect, type Page, test } from '@playwright/test';
import { signIn } from './signIn';
import { chooseInSubmenu } from './submenu';

// The user menu in the header, named after the signed-in user in the language shown.
const userMenu = (page: Page, name: string) => page.getByRole('banner').getByRole('button', { name });

// The app starts in the browser's language if it is German or English, and in German otherwise; the user menu switches
// it, and the choice holds across a reload. playwright.config.ts gives the browser German.
test('the user switches to English, keeps it across a reload, and switches back', { tag: '@app' }, async ({ page }) => {
  await signIn(page);
  await expect(userMenu(page, 'Angemeldet als developer')).toBeVisible();
  const html = page.locator('html');
  await expect(html).toHaveAttribute('lang', 'de-DE');

  await userMenu(page, 'Angemeldet als developer').click();
  await page.getByRole('menuitem', { name: 'Sprache: Deutsch' }).click();
  await chooseInSubmenu(page, page.getByRole('menuitemradio', { name: 'English' }));

  await expect(html).toHaveAttribute('lang', 'en-GB');
  await expect(userMenu(page, 'Signed in as developer')).toBeVisible();
  await userMenu(page, 'Signed in as developer').click();
  await expect(page.getByRole('menuitem', { name: 'Sign out' })).toBeVisible();
  await page.getByRole('menuitem', { name: 'Language: English' }).click();
  await expect(page.getByRole('menuitemradio', { name: 'English' })).toHaveAttribute('aria-checked', 'true');

  await page.reload();

  await expect(userMenu(page, 'Signed in as developer')).toBeVisible();
  await expect(html).toHaveAttribute('lang', 'en-GB');

  await userMenu(page, 'Signed in as developer').click();
  await page.getByRole('menuitem', { name: 'Language: English' }).click();
  await chooseInSubmenu(page, page.getByRole('menuitemradio', { name: 'Deutsch' }));

  await expect(userMenu(page, 'Angemeldet als developer')).toBeVisible();
  await expect(html).toHaveAttribute('lang', 'de-DE');
  await userMenu(page, 'Angemeldet als developer').click();
  await expect(page.getByRole('menuitem', { name: 'Abmelden' })).toBeVisible();
});

test.describe('in a browser that prefers American English', () => {
  test.use({ locale: 'en-US' });

  test('the app starts in English', { tag: '@app' }, async ({ page }) => {
    await signIn(page);

    await expect(userMenu(page, 'Signed in as developer')).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('lang', 'en-GB');
  });
});

test.describe('in a browser that prefers French', () => {
  test.use({ locale: 'fr-FR' });

  test('the app starts in German', { tag: '@app' }, async ({ page }) => {
    await signIn(page);

    await expect(userMenu(page, 'Angemeldet als developer')).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('lang', 'de-DE');
  });
});
