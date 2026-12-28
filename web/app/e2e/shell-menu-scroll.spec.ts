import { expect, type Page, test } from '@playwright/test';
import { signIn } from './signIn';
import { chooseInSubmenu } from './submenu';

// The header's menus are fixed to the window, not carried by the page (#501). reka-ui focuses a menu's content and its
// items, some of them without preventScroll; were the menu part of the page, the browser would scroll the page to show
// what was focused, and the menu with it, under the pointer (CI run 46629070164: the page scrolled by 98 px as the
// submenu opened, and the click on English met <html>). Here an item is brought into view as a focus would, on a page
// taller than the window, and nothing moves.

const userButton = (page: Page) => page.getByRole('banner').getByRole('button', { name: 'Angemeldet als developer' });

test.use({ viewport: { width: 1280, height: 600 } });

test(
  'bringing an open menu item into view leaves the page and the menu where they are',
  { tag: '@app' },
  async ({ page }) => {
    await signIn(page);
    await page.locator('main').evaluate((main) => {
      main.style.minHeight = '3000px';
    });

    await userButton(page).click();
    await page.getByRole('menuitem', { name: 'Sprache: Deutsch' }).click();
    const english = page.getByRole('menuitemradio', { name: 'English' });
    await expect(english).toBeVisible();
    // Measured once the submenu has finished opening: without reduced motion it zooms in.
    await english.evaluate((item) =>
      Promise.all((item.closest('[role="menu"]') ?? item).getAnimations({ subtree: true }).map((a) => a.finished)),
    );
    const before = await english.boundingBox();

    await english.evaluate((item) => item.scrollIntoView({ block: 'start' }));

    expect(await page.evaluate(() => window.scrollY)).toBe(0);
    expect(await english.boundingBox()).toEqual(before);
    await chooseInSubmenu(page, english);
    await expect(page.locator('html')).toHaveAttribute('lang', 'en-GB');
  },
);
