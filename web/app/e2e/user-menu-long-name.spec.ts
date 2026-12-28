import { expect, test } from '@playwright/test';

// A user whose name, as /me answers it, is a long e-mail address: on a 375 px phone the open user menu stays on the
// screen, and its label shortens with an ellipsis rather than widening the menu (#501).
test.use({ viewport: { width: 375, height: 812 } });

const name = 'apothekerin.mustermann-schulungsbeauftragte@beispiel-apotheke.de';

test('the user menu of a user with a long name stays on a phone screen', { tag: '@app' }, async ({ page }) => {
  expect(name.length).toBeGreaterThanOrEqual(60);
  await page.route(/\/api\/me(\?|$)/, (route) => route.fulfill({ json: { name } }));
  await page.goto('/');
  await page.getByLabel('Username or email').fill('developer');
  await page.getByLabel('Password', { exact: true }).fill('developer');
  await page.getByRole('button', { name: 'Sign In' }).click();

  const user = page.getByRole('banner').getByRole('button', { name: `Angemeldet als ${name}` });
  await user.click();
  const menu = page.getByRole('banner').getByRole('menu', { name: `Angemeldet als ${name}` });
  await expect(menu.getByRole('menuitem', { name: 'Abmelden' })).toBeVisible();
  await menu.evaluate((element) =>
    Promise.all(element.getAnimations({ subtree: true }).map((animation) => animation.finished)),
  );

  const box = await menu.boundingBox();
  expect(box).not.toBeNull();
  expect(box?.x ?? -1).toBeGreaterThanOrEqual(0);
  expect((box?.x ?? 0) + (box?.width ?? 0)).toBeLessThanOrEqual(375);
});
