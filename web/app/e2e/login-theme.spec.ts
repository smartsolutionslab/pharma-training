import AxeBuilder from '@axe-core/playwright';
import { expect, type Locator, type Page, test, type TestInfo } from '@playwright/test';
import { remote, userWithRequiredAction } from './keycloakAdmin';

// #502: Keycloak's login page wears the app's look, the login theme pharma-training in src/AppHost/keycloak/themes: the
// app's backdrop, one opaque card with the logo and the name, Inter, the app's primary colour, light and dark after the
// system. It opens anonymously, so this also runs against staging with E2E_BASE_URL. The screenshots it attaches are
// evidence for a pull request, not baselines: pixels differ between macOS and CI's Linux and between Keycloak releases;
// the computed styles and axe are the guard.

/** The value a CSS colour or custom property resolves to in the page, as the browser computes it for `property`. */
async function resolved(page: Page, value: string, property: 'color' | 'backgroundColor' = 'color') {
  return page.evaluate(
    ([css, name]) => {
      const probe = document.createElement('div');
      probe.style[name] = css;
      document.body.append(probe);
      const computed = getComputedStyle(probe)[name];
      probe.remove();
      return computed;
    },
    [value, property] as const,
  );
}

async function computed(locator: Locator, property: 'backgroundColor' | 'color' | 'fontFamily' | 'backgroundImage') {
  return locator.evaluate((element, name) => getComputedStyle(element)[name], property);
}

/** axe's colour-contrast over the whole page: no violation, and no element it could not decide (text on an image). */
async function expectAaContrast(page: Page) {
  const results = await new AxeBuilder({ page }).withRules(['color-contrast']).analyze();
  expect(results.violations).toEqual([]);
  expect(results.incomplete.filter((result) => result.id === 'color-contrast')).toEqual([]);
}

async function attachScreenshot(page: Page, testInfo: TestInfo, name: string) {
  await testInfo.attach(name, { body: await page.screenshot({ fullPage: true }), contentType: 'image/png' });
}

for (const colorScheme of ['light', 'dark'] as const) {
  test(
    `the login page wears the app's look in ${colorScheme}, with AA contrast`,
    { tag: '@app' },
    async ({ page }, testInfo) => {
      const logo = page.waitForResponse((response) => response.url().endsWith('/login/pharma-training/img/logo.svg'));
      await page.emulateMedia({ colorScheme, reducedMotion: 'reduce' });
      await page.goto('/');
      const username = page.getByLabel('Username or email');
      await expect(username).toBeVisible();

      // keycloak.v2 follows the system's theme with this class on <html>.
      if (colorScheme === 'dark') {
        await expect(page.locator('html')).toHaveClass(/\bpf-v5-theme-dark\b/);
      } else {
        await expect(page.locator('html')).not.toHaveClass(/\bpf-v5-theme-dark\b/);
      }

      // Inter, bundled with the theme.
      await page.evaluate(() => document.fonts.ready);
      expect(await page.evaluate(() => document.fonts.check('16px "Inter Variable"'))).toBe(true);
      const signIn = page.getByRole('button', { name: 'Sign In' });
      expect(await computed(username, 'fontFamily')).toMatch(/^"Inter Variable"/);
      expect(await computed(signIn, 'fontFamily')).toMatch(/^"Inter Variable"/);

      // The app's primary colour on the button, as the theme's own tokens resolve in this page.
      expect(await computed(signIn, 'backgroundColor')).toBe(await resolved(page, 'var(--primary)', 'backgroundColor'));
      expect(await computed(signIn, 'color')).toBe(await resolved(page, 'var(--primary-foreground)'));

      // One opaque card holding the header and the form, over the app's backdrop.
      const card = await resolved(page, 'var(--card)', 'backgroundColor');
      expect(card).not.toMatch(/^rgba\(.*,\s*0\)$|transparent/);
      expect(await computed(page.locator('#kc-header'), 'backgroundColor')).toBe(card);
      expect(await computed(page.locator('.pf-v5-c-login__main'), 'backgroundColor')).toBe(card);
      expect(await computed(page.locator('body'), 'backgroundImage')).toContain('linear-gradient');

      // The logo and the app's name in the header.
      await expect(page.locator('#kc-header-wrapper')).toHaveText('Pharma Training');
      expect((await logo).status()).toBe(200);

      await expectAaContrast(page);
      await attachScreenshot(page, testInfo, `login-${colorScheme}`);

      // A failed sign-in, by a name no account has, so no real user collects a failure on staging.
      const nobody = `nobody-${crypto.randomUUID()}`;
      await username.fill(nobody);
      await page.getByLabel('Password', { exact: true }).fill(crypto.randomUUID());
      await signIn.click();
      // keycloak.v2 shows a failed sign-in under the username field (field.ftl's input-error-<field>).
      await expect(page.locator('#input-error-username')).toBeVisible();

      await expectAaContrast(page);
      await attachScreenshot(page, testInfo, `login-error-${colorScheme}`);
    },
  );
}

// The pages a required action shows after signing in: the address to verify, a new password to set (the page users reach
// from the mail an administrator sends). They need a user with that action pending, which only the local AppHost's
// Keycloak can make here (e2e/keycloakAdmin.ts); against another environment they are skipped.
const requiredActions = [
  { action: 'VERIFY_EMAIL', pageId: 'login-login-verify-email', name: 'verify-email' },
  { action: 'UPDATE_PASSWORD', pageId: 'login-login-update-password', name: 'update-password' },
] as const;

for (const colorScheme of ['light', 'dark'] as const) {
  for (const { action, pageId, name } of requiredActions) {
    test(
      `the ${name} page wears the app's look in ${colorScheme}, with AA contrast`,
      { tag: '@app' },
      async ({ page }, testInfo) => {
        test.skip(remote, "A user with a required action is made in the local AppHost's Keycloak alone.");
        const user = userWithRequiredAction(action);
        try {
          await page.emulateMedia({ colorScheme, reducedMotion: 'reduce' });
          await page.goto('/');
          await page.getByLabel('Username or email').fill(user.username);
          await page.getByLabel('Password', { exact: true }).fill(user.password);
          await page.getByRole('button', { name: 'Sign In' }).click();

          await expect(page.locator('body')).toHaveAttribute('data-page-id', pageId);
          await expect(page.locator('#kc-header-wrapper')).toHaveText('Pharma Training');
          await page.evaluate(() => document.fonts.ready);
          const card = await resolved(page, 'var(--card)', 'backgroundColor');
          expect(await computed(page.locator('.pf-v5-c-login__main'), 'backgroundColor')).toBe(card);

          await expectAaContrast(page);
          await attachScreenshot(page, testInfo, `${name}-${colorScheme}`);
        } finally {
          user.dispose();
        }
      },
    );
  }
}
