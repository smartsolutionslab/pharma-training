import { expect, test, type Page } from '@playwright/test';
import { whereIs, withoutQueries } from './whereIs';

/**
 * How long a sign-in may take as a whole: longer than an assertion's five seconds, which a sign-in under load exceeds
 * (#430), and bounded, so a stuck sign-in fails naming where it is (#130).
 */
const signInBudget = 60_000;

/** The time a failure takes to say where the browser is (`whereIs` glances twice) and to be reported. */
const reportingTime = 5_000;

/** A failure's text without the password and without any address's query or fragment. */
function withoutSecrets(text: string, password: string) {
  return withoutQueries(text.replaceAll(password, '…'));
}

/**
 * Signs in on Keycloak's form, wherever the app sent the browser to it from: as a local user of the realm, whose
 * password is their name, or as a user a test created with a password of its own (e2e/x1Users.ts). Resolves to the bearer token the app then sends (`Authorization`'s value).
 *
 * The wait is the app's own question, `GET /api/me`, answered with success: it leaves once Keycloak has checked the
 * password and the app has its token, which under load takes longer than an assertion's five seconds (#430). An answer
 * that fails first (a token not yet stored) does not end the wait; the user menu in the header is then named after the
 * user, in German or English, whichever language the app is in. Its name, not its text: on a phone the header shows the
 * avatar alone. It then waits for the view transition to the page the sign-in left, which takes pointer events while
 * it runs, to finish.
 *
 * The whole sign-in is bounded by `budget`, and the test's timeout is lengthened by it and the time to report, so the
 * test's own timeout never ends it first, however late in the test it starts (review of #607). A sign-in that does not
 * finish within it fails with where the browser is (`whereIs`: the address without its query or fragment, the heading
 * and the alert), never the password or an address's query, not even in a cause: the staging run keeps no trace, so
 * that message is all its log shows (#130).
 */
export async function submitSignIn(page: Page, user: string, password = user, budget = signInBudget) {
  const testInfo = test.info();
  if (testInfo.timeout > 0) {
    testInfo.setTimeout(testInfo.timeout + budget + reportingTime);
  }
  const deadline = Date.now() + budget;
  const left = () => Math.max(1, deadline - Date.now());
  try {
    await page.getByLabel('Username or email').fill(user, { timeout: left() });
    await page.getByLabel('Password', { exact: true }).fill(password, { timeout: left() });
    const me = page.waitForResponse(
      (response) =>
        new URL(response.url()).pathname === '/api/me' && response.request().method() === 'GET' && response.ok(),
      { timeout: left() },
    );
    // Observed here too, so a click that fails first leaves no unhandled rejection behind.
    me.catch(() => undefined);
    await page.getByRole('button', { name: 'Sign In' }).click({ timeout: left() });
    const answer = await me;
    const escaped = user.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
    await expect(
      page.getByRole('banner').getByRole('button', { name: new RegExp(`^(Angemeldet als|Signed in as) ${escaped}$`) }),
    ).toBeVisible({ timeout: left() });
    // The app went back to the page the sign-in left (#601), a navigation after the first and so a view transition,
    // begun before the menu rendered. Until its cross-fade ends, <html> takes every pointer event: a click is retried,
    // and Playwright's fourth try scrolls the target's top to the window's (#623). Bounded by the sign-in's budget like
    // every step before it (review of #626): a transition that never ends fails here, through the catch below.
    await page.waitForFunction(() => !document.activeViewTransition, undefined, { timeout: left() });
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
    const where = withoutSecrets(await whereIs(page), password);
    throw new Error(`Signing in as ${user} did not finish: ${where}. ${reason}`, { cause: error });
  }
}

/** Opens the app, which sends the browser to Keycloak, and signs in there: see `submitSignIn`. */
export async function signIn(page: Page, user = 'developer', password = user) {
  await page.goto('/');
  return submitSignIn(page, user, password);
}
