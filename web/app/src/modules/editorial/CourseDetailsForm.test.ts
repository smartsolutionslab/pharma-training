import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { cleanup, render, screen, waitFor, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest';
import type { EditorialCourseVersionDto, EditorialCourseVersionStatus } from '@/api/generated';
import { ApiError } from '@/api/baseApi';
import { setLanguage, t } from '@/i18n';
import { errorText } from '@/i18n/errorText';
import CourseDetailsForm from './CourseDetailsForm.vue';
import { FakeXhr, fileOfSize } from './fakeXhr';

// A course version's description and thumbnail (#503), as the version page shows them in a section of their own. The
// form reads the version itself (GET /editorial/course-versions/{id}, the page's own query) and is given its id:
//   - the description: a textarea, checked here (1 to 500 characters, trimmed) before the host checks it again, with a
//     visible count; saved with PUT …/description {description}, reported with a toast, a refusal shown by its code;
//   - the thumbnail: a PNG, JPEG or WebP image of at most 2 MiB, checked before anything is sent; its way to storage is
//     the chapters' (POST …/thumbnail-uploads {type}, one PUT to the issued URL, PUT …/thumbnail {file}); the version is
//     read again and its thumbnailUrl shows as the preview; Remove sends DELETE …/thumbnail.
// A version that is no draft shows its description and thumbnail read-only, with no input at all.

const notify = vi.hoisted(() => ({ success: vi.fn(), failure: vi.fn() }));
vi.mock('@/lib/notify', () => ({ notify }));

const host = vi.fn<(input: RequestInfo | URL, init?: RequestInit) => Promise<Response>>();

const versionId = '0198c1a0-0000-7000-8000-0000000000c1';
const path = `/api/editorial/course-versions/${versionId}`;
const blobName = `course-versions/${versionId}/thumbnails/0198c1a0-0000-7000-8000-0000000000f9.png`;
const uploadUrl = `http://127.0.0.1:10000/devstoreaccount1/editorial/${blobName}?sv=2025-01-05&sr=b&sp=c&sig=abc`;
const thumbnailUrl = `http://127.0.0.1:10000/devstoreaccount1/editorial/${blobName}?sp=r&rsct=image%2Fpng&rscd=attachment&sig=def`;
const issued = {
  blobName,
  uploadUrl,
  expiresAt: '2026-12-01T15:15:00+00:00',
  contentType: 'image/png',
  maxBytes: 2_097_152,
};

/** The version as the host answers it, with the two fields #503 adds. */
type VersionWithDetails = EditorialCourseVersionDto & { description: string | null; thumbnailUrl: string | null };

function versionOf(
  status: EditorialCourseVersionStatus,
  details: { description?: string | null; thumbnailUrl?: string | null } = {},
): VersionWithDetails {
  return {
    id: versionId,
    courseId: '0198c1a0-0000-7000-8000-0000000000d1',
    number: 2,
    title: 'Hygiene in der Apotheke',
    status,
    chapters: [],
    questions: [],
    blueprint: { questions: 10, passingScorePercent: 80, validityMonths: 12 },
    description: details.description ?? null,
    thumbnailUrl: details.thumbnailUrl ?? null,
  };
}

let version: VersionWithDetails;
/** What the host answers a change below the version (PUT, POST, DELETE), by default 204. */
let changing: (method: string, path: string, body: unknown) => Promise<Response>;

beforeEach(() => {
  version = versionOf('Draft', { description: 'Hände richtig waschen und desinfizieren.' });
  changing = async (method, url) => {
    if (method === 'POST' && url === `${path}/thumbnail-uploads`) {
      return Response.json(issued);
    }
    if (method === 'PUT' && url === `${path}/thumbnail`) {
      // The host has the thumbnail now: the version read again shows it.
      version = { ...version, thumbnailUrl };
    }
    return new Response(null, { status: 204 });
  };
  host.mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'http://localhost');
    const method = init?.method ?? 'GET';
    if (method === 'GET' && url.pathname === path) {
      return Response.json(version);
    }
    if (url.pathname.startsWith(`${path}/`)) {
      return changing(method, url.pathname, init?.body === undefined ? undefined : JSON.parse(String(init.body)));
    }
    return new Response('', { status: 404 });
  });
  FakeXhr.reset();
  vi.stubGlobal('XMLHttpRequest', FakeXhr);
  vi.stubGlobal('fetch', host);
  notify.success.mockReset();
  notify.failure.mockReset();
});

afterEach(() => {
  host.mockReset();
  vi.unstubAllGlobals();
  setLanguage('de-DE', { remember: false });
});
// Without Vitest's globals, Testing Library does not unmount between tests by itself.
afterEach(cleanup);

async function renderForm() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  const utils = render(CourseDetailsForm, {
    props: { versionId },
    global: { plugins: [[VueQueryPlugin, { queryClient }]] },
  });
  // The form shows once the version is read.
  await screen.findByRole('heading', { name: t('editorial.details.title') });
  return utils;
}

const descriptionField = () => screen.getByRole('textbox', { name: t('editorial.details.description') });
const saveButton = () => screen.getByRole('button', { name: t('editorial.details.save') });
const thumbnailInput = () => screen.getByLabelText(t('editorial.details.thumbnail'));
const preview = () => screen.queryByRole('img', { name: t('editorial.details.thumbnailAlt') });

/** What the form sent to change the version, as the host received it (the reads left out). */
const changes = () =>
  host.mock.calls
    .filter(([, init]) => (init?.method ?? 'GET') !== 'GET')
    .map(([input, init]) => ({
      method: init?.method,
      path: new URL(String(input), 'http://localhost').pathname,
      body: init?.body === undefined ? undefined : (JSON.parse(String(init.body)) as unknown),
    }));

/** Replaces the description with the text, pasted so a long one is quick. */
async function enter(text: string) {
  const user = userEvent.setup();
  await user.clear(descriptionField());
  if (text !== '') {
    await user.click(descriptionField());
    await user.paste(text);
  }
  return user;
}

const problem = (status: number, code: string, detail: string) =>
  new Response(JSON.stringify({ title: 'Bad Request', status, detail, code }), {
    status,
    headers: { 'Content-Type': 'application/problem+json' },
  });

describe('a draft', () => {
  test('shows its current description in the field, with its count', async () => {
    await renderForm();

    expect(descriptionField()).toHaveValue('Hände richtig waschen und desinfizieren.');
    expect(descriptionField().tagName).toBe('TEXTAREA');
    expect(screen.getByText(t('editorial.details.descriptionCount', { count: 40, max: 500 }))).toBeInTheDocument();
  });

  test('the count follows what is typed', async () => {
    await renderForm();

    await enter('Kurz.');

    expect(
      await screen.findByText(t('editorial.details.descriptionCount', { count: 5, max: 500 })),
    ).toBeInTheDocument();
  });

  test('saving an empty description shows that it is required, below the field, and sends nothing', async () => {
    version = versionOf('Draft');
    await renderForm();
    const user = userEvent.setup();

    expect(descriptionField()).toHaveValue('');
    await user.click(saveButton());

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(t('editorial.details.descriptionRequired'));
    expect(descriptionField()).toHaveAttribute('aria-invalid', 'true');
    expect(changes()).toEqual([]);
  });

  test('saving a blank description shows that it is required and sends nothing', async () => {
    await renderForm();
    const user = await enter('   \n  ');

    await user.click(saveButton());

    expect(await screen.findByRole('alert')).toHaveTextContent(t('editorial.details.descriptionRequired'));
    expect(changes()).toEqual([]);
  });

  test('a description of 501 characters is refused by its length and sends nothing', async () => {
    await renderForm();
    const user = await enter('A'.repeat(501));

    await user.click(saveButton());

    expect(await screen.findByRole('alert')).toHaveTextContent(t('editorial.details.descriptionTooLong', { max: 500 }));
    expect(changes()).toEqual([]);
  });

  test('a description of 500 characters is saved', async () => {
    await renderForm();
    const user = await enter('A'.repeat(500));

    await user.click(saveButton());

    await waitFor(() =>
      expect(changes()).toEqual([
        { method: 'PUT', path: `${path}/description`, body: { description: 'A'.repeat(500) } },
      ]),
    );
  });

  test('saving sends the trimmed text, reports success and reads the version again', async () => {
    await renderForm();
    const user = await enter('  Händehygiene für das ganze Team.\n\nMit Übungen.  ');

    await user.click(saveButton());

    await waitFor(() =>
      expect(changes()).toEqual([
        {
          method: 'PUT',
          path: `${path}/description`,
          body: { description: 'Händehygiene für das ganze Team.\n\nMit Übungen.' },
        },
      ]),
    );
    await waitFor(() => expect(notify.success).toHaveBeenCalledExactlyOnceWith(t('editorial.details.saved')));
    expect(notify.failure).not.toHaveBeenCalled();
    await waitFor(() =>
      expect(host.mock.calls.filter(([, init]) => (init?.method ?? 'GET') === 'GET').length).toBeGreaterThan(1),
    );
  });

  test('a refusal of the host is shown by its code, in the catalog words, not the host words', async () => {
    const body = { title: 'Bad Request', status: 400, detail: 'SERVER WORDS', code: 'editorial.invalid-description' };
    changing = async () => problem(400, 'editorial.invalid-description', 'SERVER WORDS');
    await renderForm();
    const user = await enter('Eine Beschreibung.');

    await user.click(saveButton());

    const expected = errorText(new ApiError(400, JSON.stringify(body)), 'editorial.details.saveFailed');
    expect(expected).not.toBe('SERVER WORDS');
    expect(expected).not.toBe(t('editorial.details.saveFailed'));
    expect(expected).not.toBe('errors.editorial.invalid-description');
    await waitFor(() => expect(notify.failure).toHaveBeenCalledExactlyOnceWith(expected));
    expect(notify.success).not.toHaveBeenCalled();
    expect(descriptionField()).toHaveValue('Eine Beschreibung.');
  });

  test('the thumbnail input takes only PNG, JPEG and WebP', async () => {
    await renderForm();

    expect(thumbnailInput()).toHaveAttribute('type', 'file');
    expect(thumbnailInput()).toHaveAttribute('accept', 'image/png,image/jpeg,image/webp');
  });

  test.each([
    ['a GIF', () => fileOfSize('bild.gif', 'image/gif', 1_000), 'editorial.details.thumbnailWrongType'],
    ['an SVG', () => fileOfSize('bild.svg', 'image/svg+xml', 1_000), 'editorial.details.thumbnailWrongType'],
    ['a PNG of 3 MB', () => fileOfSize('bild.png', 'image/png', 3_000_000), 'editorial.details.thumbnailTooLarge'],
    [
      'a PNG of 2 MiB and a byte',
      () => fileOfSize('bild.png', 'image/png', 2_097_153),
      'editorial.details.thumbnailTooLarge',
    ],
    ['an empty PNG', () => fileOfSize('bild.png', 'image/png', 0), 'editorial.details.thumbnailEmpty'],
  ] as const)('%s is refused before any request', async (_case, file, key) => {
    await renderForm();
    const user = userEvent.setup({ applyAccept: false });

    await user.upload(thumbnailInput(), file());

    expect(await screen.findByText(t(key, { max: 2 }))).toBeInTheDocument();
    expect(changes()).toEqual([]);
    expect(FakeXhr.instances).toEqual([]);
  });

  test('a valid PNG asks for a URL of its type, goes to storage, is set as the thumbnail, and the preview shows', async () => {
    await renderForm();
    const user = userEvent.setup();
    const image = fileOfSize('bild.png', 'image/png', 120_000);
    expect(preview()).not.toBeInTheDocument();

    await user.upload(thumbnailInput(), image);

    await waitFor(() =>
      expect(changes()).toEqual([{ method: 'POST', path: `${path}/thumbnail-uploads`, body: { type: 'Png' } }]),
    );
    await waitFor(() => expect(FakeXhr.instances.filter((xhr) => xhr.sent)).toHaveLength(1));
    const xhr = FakeXhr.only();
    expect(xhr.method).toBe('PUT');
    expect(xhr.url).toBe(uploadUrl);
    expect(xhr.headers).toEqual({ 'x-ms-blob-type': 'BlockBlob', 'content-type': 'image/png' });
    expect(xhr.body).toBe(image);
    xhr.respond(201);

    await waitFor(() =>
      expect(changes()).toEqual([
        { method: 'POST', path: `${path}/thumbnail-uploads`, body: { type: 'Png' } },
        { method: 'PUT', path: `${path}/thumbnail`, body: { file: blobName } },
      ]),
    );
    const shown = await screen.findByRole('img', { name: t('editorial.details.thumbnailAlt') });
    expect(shown).toHaveAttribute('src', thumbnailUrl);
    await waitFor(() => expect(notify.success).toHaveBeenCalledWith(t('editorial.details.thumbnailSaved')));
  });

  test.each([
    ['image/jpeg', 'bild.jpg', 'Jpeg'],
    ['image/webp', 'bild.webp', 'Webp'],
  ] as const)('a %s asks for a URL of type %s', async (type, name, expected) => {
    await renderForm();
    const user = userEvent.setup();

    await user.upload(thumbnailInput(), fileOfSize(name, type, 1_000));

    await waitFor(() =>
      expect(changes()).toEqual([{ method: 'POST', path: `${path}/thumbnail-uploads`, body: { type: expected } }]),
    );
  });

  test('the current thumbnail shows as the preview, and Remove sends DELETE', async () => {
    version = versionOf('Draft', { description: 'Text', thumbnailUrl });
    changing = async (method, url) => {
      if (method === 'DELETE' && url === `${path}/thumbnail`) {
        version = { ...version, thumbnailUrl: null };
      }
      return new Response(null, { status: 204 });
    };
    await renderForm();
    const user = userEvent.setup();
    expect(preview()).toHaveAttribute('src', thumbnailUrl);

    await user.click(screen.getByRole('button', { name: t('editorial.details.removeThumbnail') }));

    await waitFor(() => expect(changes()).toEqual([{ method: 'DELETE', path: `${path}/thumbnail`, body: undefined }]));
    await waitFor(() => expect(preview()).not.toBeInTheDocument());
  });

  test('without a thumbnail there is nothing to remove', async () => {
    await renderForm();

    expect(screen.queryByRole('button', { name: t('editorial.details.removeThumbnail') })).not.toBeInTheDocument();
  });
});

describe.each(['InReview', 'Published', 'Superseded', 'Retired'] as const)('a version %s', (status) => {
  test('shows its description and thumbnail as text and image, with no input', async () => {
    version = versionOf(status, { description: 'Hände richtig waschen.', thumbnailUrl });
    await renderForm();

    const section = screen.getByRole('region', { name: t('editorial.details.title') });
    expect(within(section).getByText('Hände richtig waschen.')).toBeInTheDocument();
    expect(within(section).getByRole('img', { name: t('editorial.details.thumbnailAlt') })).toHaveAttribute(
      'src',
      thumbnailUrl,
    );
    expect(within(section).queryByRole('textbox')).not.toBeInTheDocument();
    expect(section.querySelector('input')).toBeNull();
    expect(within(section).queryByRole('button')).not.toBeInTheDocument();
  });
});

// The German texts the end-to-end test (e2e/editorial-course-details.spec.ts) finds the form by, and their English.
describe('says', () => {
  const texts: [string, Record<string, unknown>, string, string][] = [
    ['editorial.details.title', {}, 'Beschreibung und Vorschaubild', 'Description and thumbnail'],
    ['editorial.details.description', {}, 'Beschreibung', 'Description'],
    ['editorial.details.save', {}, 'Beschreibung speichern', 'Save description'],
    ['editorial.details.thumbnail', {}, 'Vorschaubild', 'Thumbnail'],
    ['editorial.details.thumbnailAlt', {}, 'Aktuelles Vorschaubild', 'Current thumbnail'],
    ['editorial.details.removeThumbnail', {}, 'Vorschaubild entfernen', 'Remove thumbnail'],
    [
      'errors.editorial.description-missing',
      {},
      'Eine Schulung braucht eine Beschreibung, bevor sie eingereicht oder veröffentlicht wird.',
      'A course needs a description before it is submitted or published.',
    ],
  ];

  test.each(texts)('%s in German', (key, values, german) => {
    expect(t(key, values)).toBe(german);
  });

  test.each(texts)('%s in English', (key, values, _german, english) => {
    setLanguage('en-GB', { remember: false });

    expect(t(key, values)).toBe(english);
  });

  test.each([
    'editorial.details.descriptionCount',
    'editorial.details.descriptionRequired',
    'editorial.details.descriptionTooLong',
    'editorial.details.saved',
    'editorial.details.saveFailed',
    'editorial.details.thumbnailSaved',
    'editorial.details.thumbnailWrongType',
    'editorial.details.thumbnailTooLarge',
    'editorial.details.thumbnailEmpty',
    'errors.editorial.invalid-description',
    'errors.editorial.description-missing',
    'errors.editorial.invalid-thumbnail-type',
    'errors.editorial.invalid-thumbnail-file',
    'errors.editorial.thumbnail-not-accepted',
  ])('%s has a text in both languages', (key) => {
    expect(t(key, { count: 1, max: 500 })).not.toBe(key);
    setLanguage('en-GB', { remember: false });
    expect(t(key, { count: 1, max: 500 })).not.toBe(key);
  });
});
