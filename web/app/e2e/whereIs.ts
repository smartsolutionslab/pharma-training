import type { Page } from '@playwright/test';

/** The longest a heading or an alert is quoted, so a page full of text cannot flood the log. */
const longest = 160;

/** How long each part of the description may take: the page may be gone or stuck itself. */
const glance = 1_000;

/** An address in a text up to its query or fragment, where a callback's code and state would be. */
const addressWithSecrets = /(\bhttps?:\/\/[^\s"'`<>?#]*)[?#][^\s"'`<>]*/g;

/** A text with every address cut before its query or fragment. */
export function withoutQueries(text: string) {
  return text.replace(addressWithSecrets, '$1');
}

function quoted(text: string | null) {
  const flat = withoutQueries((text ?? '').replace(/\s+/g, ' ').trim());
  return flat === '' ? undefined : `"${flat.length > longest ? `${flat.slice(0, longest)}…` : flat}"`;
}

/**
 * Where the browser is, for a failure's message: the address without its query or fragment, where a state, a code or
 * a token would be, and the page's first heading and first alert (Keycloak shows its errors as one), whose addresses
 * lose their query and fragment as well. The staging run
 * keeps no trace (x1-staging.yml), so this is all its log shows of the page a step got stuck on (#130).
 */
export async function whereIs(page: Page) {
  let address: string;
  try {
    const url = new URL(page.url());
    address = url.origin === 'null' ? `${url.protocol}${url.pathname}` : `${url.origin}${url.pathname}`;
  } catch {
    address = '(no address)';
  }
  const heading = quoted(
    await page
      .locator('h1')
      .first()
      .textContent({ timeout: glance })
      .catch(() => null),
  );
  const alert = quoted(
    await page
      .locator('[role="alert"], #kc-error-message, .alert-error')
      .first()
      .textContent({ timeout: glance })
      .catch(() => null),
  );
  return [
    `the page was ${address}`,
    heading === undefined ? undefined : `heading ${heading}`,
    alert === undefined ? undefined : `alert ${alert}`,
  ]
    .filter((part) => part !== undefined)
    .join(', ');
}
