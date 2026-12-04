import { expect, test, type Page } from '@playwright/test';
import { whereIs } from './whereIs';

/**
 * How long a sign-in may take, each wait on its own: longer than an assertion's five seconds, which a sign-in under load
 * exceeds (#430), and half the test's timeout at most, so a stuck sign-in fails naming where it is before the test's
 * own timeout ends it without a word (#130, review of #607).
 */
function signInWait() {
  const longest = 60_000;
  const budget = test.info().timeout;
  return budget > 0 ? Math.min(longest, budget / 2) : longest;
}

/** An address in a failure's text up to its query or fragment, where a callback's code and state would be. */
const addressWithSecrets = /(\bhttps?:\/\/[^\s"'`<>?#]*)[?#][^\s"'`<>]*/g;

/** A failure's text without the password and without any address's query or fragment. */
function withoutSecrets(text: string, password: string) {
  return text.replaceAll(password, '…').replace(addressWithSecrets, '$1');
}

/**
 * Signs in on Keycloak's form, wherever the app sent the browser to it from: as a local user of the realm, whose
 * password is their name, or as a user a test created with a password of its own (e2e/x1Users.ts). Resolves to the bearer token the app then sends (`Authorization`'s value).
 *
 * The wait is the app's own question, `GET /api/me`, answered with success: it leaves once Keycloak has checked the
 * password and the app has its token, which under load takes longer than an assertion's five seconds (#430). An answer
 * that fails first (a token not yet stored) does not end the wait; the user menu in the header is then named after the
 * user, in German or English, whichever language the app is in. Its name, not its text: on a phone the header shows the
 * avatar alone.
 *
 * Each wait is bounded by `wait`. A sign-in that does not finish within it fails with where the browser is
 * (`whereIs`: the address without its query or fragment, the heading and the alert), never the password or an
 * address's query, not even in a cause: the staging run keeps no trace, so that message is all its log shows (#130).
 */
export async function submitSignIn(page: Page, user: string, password = user, wait = signInWait()) {
  try {
    await page.getByLabel('Username or email').fill(user, { timeout: wait });
    await page.getByLabel('Password', { exact: true }).fill(password, { timeout: wait });
    const me = page.waitForResponse(
      (response) =>
        new URL(response.url()).pathname === '/api/me' && response.request().method() === 'GET' && response.ok(),
      { timeout: wait },
    );
    // Observed here too, so a click that fails first leaves no unhandled rejection behind.
    me.catch(() => undefined);
    await page.getByRole('button', { name: 'Sign In' }).click({ timeout: wait });
    const answer = await me;
    const escaped = user.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
    await expect(
      page.getByRole('banner').getByRole('button', { name: new RegExp(`^(Angemeldet als|Signed in as) ${escaped}$`) }),
    ).toBeVisible({ timeout: wait });
    return answer.request().headers()['authorization'] ?? '';
  } catch (error) {
    // Playwright's error quotes in its call log what a fill typed, the password among it, and where a click navigated,
    // a callback's code and state among it; the reporter prints a cause after the message (review of #607). Both are
    // taken out of its message and stack before it is one.
    if (error instanceof Error) {
      error.message = withoutSecrets(error.message, password);
      error.stack = error.stack === undefined ? undefined : withoutSecrets(error.stack, password);
    }
    const reason = error instanceof Error ? (error.message.split('\n')[0] ?? '') : '';
    throw new Error(`Signing in as ${user} did not finish: ${await whereIs(page)}. ${reason}`, { cause: error });
  }
}

/** Opens the app, which sends the browser to Keycloak, and signs in there: see `submitSignIn`. */
export async function signIn(page: Page, user = 'developer', password = user) {
  await page.goto('/');
  return submitSignIn(page, user, password);
}
