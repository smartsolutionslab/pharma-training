import { expect, type Locator, type Page, test } from '@playwright/test';
import { signIn } from './signIn';

// The header's menus render inside the header (#501). Whatever the page beneath positions (a table's sticky header, its
// Columns control), an open menu is painted above it: across each item, the item is what the user sees.

/** Whether the item is the topmost thing painted across its width, at its left, its centre and its right. An open menu
 * makes the body ignore the pointer, so the check lets it take the pointer for a moment: elementFromPoint then answers
 * what is painted there, not what is hit. */
const paintedOnTop = (item: Locator) =>
  item.evaluate((element) => {
    const box = element.getBoundingClientRect();
    const before = document.body.style.pointerEvents;
    document.body.style.pointerEvents = 'auto';
    const covered = [0.1, 0.5, 0.9].filter((share) => {
      const top = document.elementFromPoint(box.left + box.width * share, box.top + box.height / 2);
      return top === null || !element.contains(top);
    });
    document.body.style.pointerEvents = before;
    return covered.length === 0;
  });

const userButton = (page: Page) => page.getByRole('banner').getByRole('button', { name: 'Angemeldet als developer' });

test.use({ viewport: { width: 1280, height: 800 } });

test(
  "the user menu is painted above the certificates' table",
  { tag: ['@app', '@certification'] },
  async ({ page }) => {
    await signIn(page);
    await page.goto('/certification');
    await expect(page.getByRole('table')).toBeVisible();

    await userButton(page).click();
    const menu = page.getByRole('banner').getByRole('menu', { name: 'Angemeldet als developer' });
    await expect(menu.getByRole('menuitem', { name: 'Abmelden' })).toBeVisible();

    for (const item of await menu.getByRole('menuitem').all()) {
      expect(await paintedOnTop(item), (await item.textContent()) ?? undefined).toBe(true);
    }
  },
);
