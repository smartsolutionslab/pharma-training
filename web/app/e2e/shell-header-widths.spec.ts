import { expect, type Page, test } from '@playwright/test';
import { signIn } from './signIn';

// Beside the expanded sidebar the header has far less room than the window: at 768 px about 500 px. Its controls
// compact by the header's own width, so the breadcrumbs, the search and the user still fit, and nothing scrolls
// sideways (#501).

const userButton = (page: Page) => page.getByRole('banner').getByRole('button', { name: 'Angemeldet als developer' });

/** Whether the page is wider than the viewport, so the user would scroll sideways. */
const scrollsSideways = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth);

for (const viewport of [
  { width: 768, height: 1024 },
  { width: 1024, height: 768 },
]) {
  test.describe(`at ${viewport.width} px with the sidebar expanded`, () => {
    test.use({ viewport });

    for (const address of ['/', '/certification']) {
      test(
        `on ${address} the header's controls stay inside the window`,
        { tag: ['@app', '@certification'] },
        async ({ page }) => {
          await signIn(page);
          await page.goto(address);
          await expect(userButton(page)).toBeVisible();
          await expect(page.getByRole('navigation', { name: 'Bereiche' })).toBeVisible();

          const banner = await page.getByRole('banner').boundingBox();
          const user = await userButton(page).boundingBox();
          const search = await page
            .getByRole('banner')
            .getByRole('button', { name: /^Seite suchen/ })
            .boundingBox();
          expect(banner).not.toBeNull();
          expect(user).not.toBeNull();
          expect(search).not.toBeNull();
          const right = (banner?.x ?? 0) + (banner?.width ?? 0);
          expect(right).toBeLessThanOrEqual(viewport.width);
          expect((user?.x ?? 0) + (user?.width ?? 0)).toBeLessThanOrEqual(right);
          expect((search?.x ?? 0) + (search?.width ?? 0)).toBeLessThanOrEqual(user?.x ?? 0);
          expect(await scrollsSideways(page)).toBe(false);
        },
      );
    }
  });
}
