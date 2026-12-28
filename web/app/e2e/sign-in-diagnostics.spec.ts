import { expect, test } from '@playwright/test';
import { submitSignIn } from './signIn';

/**
 * A sign-in that never reaches Keycloak's form fails within the wait it is given, and says where the browser is: the
 * address without its query or fragment (where a state, a code or a token would be), the page's heading and its alert.
 * The staging run keeps no trace (x1-staging.yml), so this message is all its log shows of a stuck sign-in (#130).
 */
test(
  'a sign-in stuck on a page without the form fails in time and names the page, never its query',
  { tag: '@app' },
  async ({ page }) => {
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
  },
);

/**
 * The same when the form is there but the password cannot be typed (a disabled field): Playwright's own error for that
 * fill quotes the value in its call log, so the failure keeps it out of its message, its stack and any cause the
 * reporter would print after it (review of #607).
 */
test(
  'a sign-in stuck at the password names the page and never the password, not even in a cause',
  { tag: '@app' },
  async ({ page }) => {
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
  },
);

/**
 * The same when Sign In is clicked and the way back to the app answers but sends the browser on to a page that never
 * does: Playwright's call log for the click names the navigation (`navigated to "…?code=…"`), so no address in the
 * reported error chain keeps its query or fragment (review of #607).
 */
test(
  'a sign-in stuck on the way back names no code or state anywhere in its error chain',
  { tag: '@app' },
  async ({ page }) => {
    const address = 'https://auth.sign-in-diagnostics.test/realms/pharma-training/protocol/openid-connect/auth';
    const callback = 'https://host.sign-in-diagnostics.test/';
    const onward = 'https://onward.sign-in-diagnostics.test/';
    await page.route(`${address}*`, (route) =>
      route.fulfill({
        contentType: 'text/html; charset=utf-8',
        body:
          '<!doctype html><title>x</title><h1>Anmelden</h1><form onsubmit="event.preventDefault(); location.href = ' +
          `'${callback}?code=code-that-must-not-show&state=state-that-must-not-show#iss=fragment-that-must-not-show'">` +
          '<label>Username or email <input name="username"></label>' +
          '<label>Password <input name="password" type="password"></label>' +
          '<button type="submit">Sign In</button></form>',
      }),
    );
    await page.route(`${callback}*`, (route) =>
      route.fulfill({
        contentType: 'text/html; charset=utf-8',
        body: `<script>location.href = '${onward}?session_state=session-that-must-not-show'</script>`,
      }),
    );
    // The page after it never answers, so the click's navigation never finishes.
    await page.route(`${onward}*`, () => undefined);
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
    const chain = reported.join('\n');
    expect(chain).not.toContain('code-that-must-not-show');
    expect(chain).not.toContain('state-that-must-not-show');
    expect(chain).not.toContain('fragment-that-must-not-show');
    expect(chain).not.toContain('session-that-must-not-show');
    expect(chain).not.toContain('password-that-must-not-show');
  },
);

/**
 * The page's own text is quoted too, and a page can show an address or what was typed: Keycloak's error page shows the
 * request it refused. Neither reaches the message, whose heading and alert lose an address's query and fragment and the
 * password (review of #607).
 */
test(
  'a sign-in stuck on a page that shows a callback address and the password quotes neither',
  { tag: '@app' },
  async ({ page }) => {
    const address = 'https://auth.sign-in-diagnostics.test/realms/pharma-training/protocol/openid-connect/auth';
    await page.route(`${address}*`, (route) =>
      route.fulfill({
        contentType: 'text/html; charset=utf-8',
        body:
          '<!doctype html><title>x</title><h1>Not signed in as password-that-must-not-show</h1>' +
          '<p role="alert">Back to https://host.sign-in-diagnostics.test/?code=code-that-must-not-show#state=state-that-must-not-show refused</p>',
      }),
    );
    await page.goto(address);

    const failure = await submitSignIn(page, 'x1-employee', 'password-that-must-not-show', 2_000).then(
      () => undefined,
      (error: unknown) => error,
    );

    expect(failure, 'the sign-in did not fail').toBeInstanceOf(Error);
    const message = failure instanceof Error ? failure.message : '';
    expect(message).toContain('https://host.sign-in-diagnostics.test/');
    expect(message).not.toContain('code-that-must-not-show');
    expect(message).not.toContain('state-that-must-not-show');
    expect(message).not.toContain('password-that-must-not-show');
  },
);

/**
 * A sign-in late in a test still reports where it is, rather than being ended by the test's own timeout without a
 * word: it is bounded as a whole, and the test is given that bound and the time to report on top of what it has left
 * (review of #607).
 */
test(
  'a sign-in that starts late in its test still fails with where the browser is',
  { tag: '@app' },
  async ({ page }) => {
    test.setTimeout(10_000);
    const address = 'https://auth.sign-in-diagnostics.test/realms/pharma-training/protocol/openid-connect/auth';
    await page.route(`${address}*`, (route) =>
      route.fulfill({ contentType: 'text/html; charset=utf-8', body: '<!doctype html><title>x</title><h1>Leer</h1>' }),
    );
    await page.goto(address);
    // Most of the test's time is gone before the sign-in starts.
    await expect(page.getByRole('heading', { name: 'Nie da' }))
      .toBeVisible({ timeout: 6_000 })
      .catch(() => undefined);

    // A budget longer than the four seconds the test has left, as the default is for a test that starts it late.
    const failure = await submitSignIn(page, 'x1-employee', 'password-that-must-not-show', 8_000).then(
      () => undefined,
      (error: unknown) => (error instanceof Error ? error.message : String(error)),
    );

    expect(failure).toContain(`the page was ${address}`);
  },
);
