import { expect, test } from '@playwright/test';
import { submitSignIn } from './signIn';

/**
 * A sign-in that never reaches Keycloak's form fails within the wait it is given, and says where the browser is: the
 * address without its query or fragment (where a state, a code or a token would be), the page's heading and its alert.
 * The staging run keeps no trace (x1-staging.yml), so this message is all its log shows of a stuck sign-in (#130).
 */
test('a sign-in stuck on a page without the form fails in time and names the page, never its query', async ({
  page,
}) => {
  const address = 'https://auth.sign-in-diagnostics.test/realms/pharma-training/protocol/openid-connect/auth';
  await page.route(`${address}*`, (route) =>
    route.fulfill({
      contentType: 'text/html; charset=utf-8',
      body: '<!doctype html><title>x</title><h1>Wir bitten um Entschuldigung …</h1><p role="alert">Ungültiger Parameter: redirect_uri</p>',
    }),
  );
  await page.goto(`${address}?client_id=web&state=state-that-must-not-show#code=code-that-must-not-show`);

  const started = Date.now();
  const failure = await submitSignIn(page, 'x1-employee', 'password-that-must-not-show', 2_000).then(
    () => undefined,
    (error: unknown) => (error instanceof Error ? error.message : String(error)),
  );

  expect(failure, 'the sign-in did not fail').toBeDefined();
  expect(Date.now() - started).toBeLessThan(15_000);
  expect(failure).toContain(address);
  expect(failure).toContain('Wir bitten um Entschuldigung');
  expect(failure).toContain('Ungültiger Parameter: redirect_uri');
  expect(failure).not.toContain('state-that-must-not-show');
  expect(failure).not.toContain('code-that-must-not-show');
  expect(failure).not.toContain('password-that-must-not-show');
});

/**
 * The same when the form is there but the password cannot be typed (a disabled field): Playwright's own error for that
 * fill quotes the value in its call log, so the failure keeps it out of its message, its stack and any cause the
 * reporter would print after it (review of #607).
 */
test('a sign-in stuck at the password names the page and never the password, not even in a cause', async ({ page }) => {
  const address = 'https://auth.sign-in-diagnostics.test/realms/pharma-training/protocol/openid-connect/auth';
  await page.route(`${address}*`, (route) =>
    route.fulfill({
      contentType: 'text/html; charset=utf-8',
      body:
        '<!doctype html><title>x</title><h1>Anmelden</h1><form>' +
        '<label>Username or email <input name="username"></label>' +
        '<label>Password <input name="password" type="password" disabled></label></form>',
    }),
  );
  await page.goto(address);

  const failure = await submitSignIn(page, 'x1-employee', 'password-that-must-not-show', 2_000).then(
    () => undefined,
    (error: unknown) => error,
  );

  expect(failure, 'the sign-in did not fail').toBeInstanceOf(Error);
  const reported: string[] = [];
  for (let error: unknown = failure; error instanceof Error; error = error.cause) {
    reported.push(error.message, error.stack ?? '');
  }
  expect(reported.join('\n')).toContain(address);
  expect(reported.join('\n')).not.toContain('password-that-must-not-show');
});
