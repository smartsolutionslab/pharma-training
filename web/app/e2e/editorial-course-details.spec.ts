import { type APIRequestContext, expect, type Page, test } from '@playwright/test';
import { signIn } from './signIn';

// A course version's description and thumbnail (#503), as the realm's local user `editor` sets them on the version's
// page against the AppHost: the description is saved, a PNG goes from the browser to Azurite with one PUT to the upload
// URL the host issued and is set as the thumbnail, and the preview <img> shows it. The preview's URL is signed with an
// attachment disposition (Content-Disposition: attachment, ADR 0002 keeps inline for PDF and MP4); this test is what
// proves Chromium still renders such an image in an <img> (naturalWidth > 0). Then the version is submitted; a draft
// without a description is refused with the translated description-missing text. Keycloak's login is English.

/** A PNG of one transparent pixel. */
const onePixelPng = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==',
  'base64',
);

/** Signs in as editor and starts a course from the inbox; resolves to its first version's id and the editor's token. */
async function startCourse(page: Page, title: string) {
  const authorization = await signIn(page, 'editor');
  await page.goto('/editorial');
  await page.getByRole('button', { name: 'Neue Schulung' }).first().click();
  const dialog = page.getByRole('dialog', { name: 'Neue Schulung anlegen' });
  await dialog.getByRole('textbox', { name: 'Titel' }).fill(title);
  await dialog.getByRole('button', { name: 'Anlegen', exact: true }).click();
  await expect(page).toHaveURL(/\/editorial\/versions\/[0-9a-f-]{36}$/);
  await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible();
  const id = new URL(page.url()).pathname.split('/').at(-1) ?? '';
  return { id, authorization };
}

/** Calls the editorial API as the editor; fails the test on anything outside 2xx, naming the call. */
async function call(
  request: APIRequestContext,
  authorization: string,
  method: 'GET' | 'POST' | 'PUT',
  path: string,
  data?: unknown,
) {
  const response = await request.fetch(`/api/editorial/course-versions/${path}`, {
    method,
    headers: { Authorization: authorization },
    ...(data === undefined ? {} : { data }),
  });
  expect(response.ok(), `${method} ${path} answered ${response.status()}: ${await response.text()}`).toBe(true);
  return response;
}

/** Makes the draft ready to submit but for its description: a text chapter, a blueprint of one question, approved. */
async function prepare(request: APIRequestContext, authorization: string, id: string) {
  const chapter = (await (
    await call(request, authorization, 'POST', `${id}/chapters`, {
      title: 'Einleitung',
      kind: 'Text',
      text: '# Willkommen\n\nDas ist **wichtig**.',
    })
  ).json()) as string;
  await call(request, authorization, 'PUT', `${id}/blueprint`, {
    questions: 1,
    passingScorePercent: 80,
    validityMonths: 12,
  });
  const question = (await (
    await call(request, authorization, 'POST', `${id}/questions`, {
      chapterId: chapter,
      text: 'Wie lange waschen Sie die Hände?',
      type: 'SingleChoice',
      options: [
        { text: '30 Sekunden', correct: true },
        { text: '5 Sekunden', correct: false },
      ],
    })
  ).json()) as string;
  await call(request, authorization, 'POST', `${id}/questions/${question}/approve`);
}

test(
  'an editor sets a description and a PNG thumbnail, the preview renders, and the version is submitted',
  { tag: '@editorial' },
  async ({ page }) => {
    const { id, authorization } = await startCourse(page, `E2E Beschreibung ${Date.now()}`);
    await prepare(page.request, authorization, id);
    await page.reload();

    const details = page.getByRole('region', { name: 'Beschreibung und Vorschaubild' });
    await details.getByRole('textbox', { name: 'Beschreibung' }).fill('Hände richtig waschen.\n\nMit Übungen.');
    await details.getByRole('button', { name: 'Beschreibung speichern' }).click();
    await expect(page.getByRole('status').filter({ hasText: /Beschreibung/ })).toBeVisible();

    const putting = page.waitForRequest((request) => request.method() === 'PUT' && request.url().includes('sp=c'));
    const stored = page.waitForResponse(
      (response) => response.request().method() === 'PUT' && response.url().includes('sp=c'),
    );
    await details
      .getByLabel('Vorschaubild')
      .setInputFiles({ name: 'bild.png', mimeType: 'image/png', buffer: onePixelPng });

    const headers = await (await putting).allHeaders();
    expect(headers['x-ms-blob-type']).toBe('BlockBlob');
    expect(headers['content-type']).toBe('image/png');
    expect(headers.authorization).toBeUndefined();
    expect((await stored).status()).toBe(201);

    const preview = details.getByRole('img', { name: 'Aktuelles Vorschaubild' });
    await expect(preview).toBeVisible();
    const src = (await preview.getAttribute('src')) ?? '';
    expect(new URL(src).searchParams.get('rscd')).toBe('attachment');
    await expect
      .poll(() => preview.evaluate((image: HTMLImageElement) => image.complete && image.naturalWidth))
      .toBeGreaterThan(0);

    await page.reload();
    await expect(details.getByRole('textbox', { name: 'Beschreibung' })).toHaveValue(
      'Hände richtig waschen.\n\nMit Übungen.',
    );
    await expect(details.getByRole('img', { name: 'Aktuelles Vorschaubild' })).toBeVisible();

    const workflow = page.getByRole('region', { name: 'Prüfung und Veröffentlichung' });
    await workflow.getByRole('button', { name: 'Zur Prüfung einreichen' }).click();
    await expect(page.getByRole('status').filter({ hasText: 'Version 1 ist zur Prüfung eingereicht.' })).toBeVisible();
    await expect(details.getByRole('textbox')).toHaveCount(0);
    await expect(details.getByText('Hände richtig waschen.')).toBeVisible();
  },
);

test(
  'a draft without a description is refused when submitted, in the translated words',
  { tag: '@editorial' },
  async ({ page }) => {
    const { id, authorization } = await startCourse(page, `E2E Ohne Beschreibung ${Date.now()}`);
    await prepare(page.request, authorization, id);
    await page.reload();

    const workflow = page.getByRole('region', { name: 'Prüfung und Veröffentlichung' });
    await expect(
      workflow.getByRole('listitem').filter({ hasText: 'Die Schulung braucht eine Beschreibung.' }),
    ).toContainText('Offen:');
    const submitted = page.waitForResponse(
      (response) => response.request().method() === 'POST' && response.url().endsWith(`/course-versions/${id}/submit`),
    );
    await workflow.getByRole('button', { name: 'Zur Prüfung einreichen' }).click();

    expect((await submitted).status()).toBe(409);
    await expect(
      page.getByRole('alert').filter({
        hasText: 'Eine Schulung braucht eine Beschreibung, bevor sie eingereicht oder veröffentlicht wird.',
      }),
    ).toBeVisible();
    await expect(page.getByText('Entwurf', { exact: true })).toBeVisible();
  },
);
