import { expect, type Page, test } from '@playwright/test';
import { signIn } from './signIn';

// #501: the signed-in user is top right in the header, beside the search, as an avatar and a name that open a menu;
// the sidebar's foot holds only the theme switch, one button.

/** The user menu's button, named after the developer whatever the width. */
const userButton = (page: Page) => page.getByRole('banner').getByRole('button', { name: 'Angemeldet als developer' });

/** Whether the page is wider than the viewport, so the user would scroll sideways. */
const scrollsSideways = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth);

test.describe('on the desktop', () => {
  test.use({ viewport: { width: 1280, height: 800 } });

  test("the header shows the search, then the user's avatar and name", { tag: '@app' }, async ({ page }) => {
    await signIn(page);

    const search = page.getByRole('banner').getByRole('button', { name: /^Seite suchen/ });
    await expect(search).toBeVisible();
    await expect(userButton(page)).toBeVisible();
    await expect(userButton(page).getByText('developer', { exact: true })).toBeVisible();
    const searchBox = await search.boundingBox();
    const userBox = await userButton(page).boundingBox();
    expect(searchBox).not.toBeNull();
    expect(userBox).not.toBeNull();
    expect(userBox?.x ?? 0).toBeGreaterThan((searchBox?.x ?? 0) + (searchBox?.width ?? 0) - 1);

    const footer = page.locator('[data-sidebar="footer"]');
    await expect(footer.getByRole('button')).toHaveCount(1);
    await expect(footer.getByRole('button', { name: 'Farbschema: System' })).toBeVisible();
  });

  test('the theme chosen in the sidebar holds across a reload', { tag: '@app' }, async ({ page }) => {
    await signIn(page);
    const html = page.locator('html');

    await page.getByRole('button', { name: 'Farbschema: System' }).click();
    await page.getByRole('menuitemradio', { name: 'Dunkel' }).click();
    await expect(html).toHaveClass(/\bdark\b/);

    await page.reload();

    await expect(userButton(page)).toBeVisible();
    await expect(html).toHaveClass(/\bdark\b/);
    await expect(page.getByRole('button', { name: 'Farbschema: Dunkel' })).toBeVisible();
  });
});

test.describe('on a 375 px phone', () => {
  test.use({ viewport: { width: 375, height: 812 } });

  test('the user is the avatar alone, still named, and nothing scrolls sideways', { tag: '@app' }, async ({ page }) => {
    await signIn(page);

    await expect(userButton(page)).toBeVisible();
    await expect(userButton(page).getByText('developer', { exact: true })).toBeHidden();
    expect(await scrollsSideways(page)).toBe(false);

    await userButton(page).click();

    await expect(page.getByRole('banner').getByRole('menuitem', { name: 'Abmelden' })).toBeVisible();
  });
});
