import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import type { EditorialCourseVersionDto } from '@/api/generated';
import { ApiError } from '@/api/baseApi';
import { t } from '@/i18n';
import { errorText } from '@/i18n/errorText';
import CourseDetailsForm from './CourseDetailsForm.vue';
import { FakeXhr, fileOfSize } from './fakeXhr';

// What the review of #503's form asked for, beyond CourseDetailsForm.test.ts: the description is counted as the host
// counts it (UTF-16 units) and trimmed as it is sent; a refusal of the description by the host shows at the field;
// a thumbnail's attach is not cancellable and the version is read again whatever came of a request; an expired
// preview is read again once; the file input rests while the thumbnail is removed; a file the issued limit refuses
// names that limit.

const notify = vi.hoisted(() => ({ success: vi.fn(), failure: vi.fn() }));
vi.mock('@/lib/notify', () => ({ notify }));

const host = vi.fn<(input: RequestInfo | URL, init?: RequestInit) => Promise<Response>>();

const versionId = '0198c1a0-0000-7000-8000-0000000000c1';
const path = `/api/editorial/course-versions/${versionId}`;
const blobName = `course-versions/${versionId}/thumbnails/0198c1a0-0000-7000-8000-0000000000f9.png`;
const uploadUrl = `http://127.0.0.1:10000/devstoreaccount1/editorial/${blobName}?sv=2025-01-05&sr=b&sp=c&sig=abc`;
const thumbnailUrl = `http://127.0.0.1:10000/devstoreaccount1/editorial/${blobName}?sp=r&sig=def`;
let issued: { blobName: string; uploadUrl: string; expiresAt: string; contentType: string; maxBytes: number };

let version: EditorialCourseVersionDto;
let changing: (method: string, path: string) => Promise<Response>;

beforeEach(() => {
  issued = {
    blobName,
    uploadUrl,
    expiresAt: '2026-12-01T15:15:00+00:00',
    contentType: 'image/png',
    maxBytes: 2_097_152,
  };
  version = {
    id: versionId,
    courseId: '0198c1a0-0000-7000-8000-0000000000d1',
    number: 2,
    title: 'Hygiene in der Apotheke',
    status: 'Draft',
    chapters: [],
    questions: [],
    blueprint: { questions: 10, passingScorePercent: 80, validityMonths: 12 },
    description: 'Hände richtig waschen.',
    thumbnailUrl: null,
  };
  changing = async (method, url) =>
    method === 'POST' && url === `${path}/thumbnail-uploads`
      ? Response.json(issued)
      : new Response(null, { status: 204 });
  host.mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'http://localhost');
    const method = init?.method ?? 'GET';
    if (method === 'GET' && url.pathname === path) {
      return Response.json(version);
    }
    if (url.pathname.startsWith(`${path}/`)) {
      return changing(method, url.pathname);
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
});
afterEach(cleanup);

async function renderForm() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  render(CourseDetailsForm, { props: { versionId }, global: { plugins: [[VueQueryPlugin, { queryClient }]] } });
  await screen.findByRole('heading', { name: t('editorial.details.title') });
}

const descriptionField = () => screen.getByRole('textbox', { name: t('editorial.details.description') });
const thumbnailInput = () => screen.getByLabelText(t('editorial.details.thumbnail'));
const reads = () => host.mock.calls.filter(([, init]) => (init?.method ?? 'GET') === 'GET').length;
const changes = () => host.mock.calls.filter(([, init]) => (init?.method ?? 'GET') !== 'GET');
const problem = (status: number, code: string) =>
  new Response(JSON.stringify({ title: 'Refused', status, detail: 'SERVER WORDS', code }), {
    status,
    headers: { 'Content-Type': 'application/problem+json' },
  });

async function enter(text: string) {
  const user = userEvent.setup();
  await user.clear(descriptionField());
  await user.click(descriptionField());
  await user.paste(text);
  return user;
}

test('251 astral characters are 502 UTF-16 units, as the host counts: refused here, and nothing is sent', async () => {
  await renderForm();
  const user = await enter('😀'.repeat(251));

  expect(screen.getByText(t('editorial.details.descriptionCount', { count: 502, max: 500 }))).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: t('editorial.details.save') }));

  expect(await screen.findByRole('alert')).toHaveTextContent(t('editorial.details.descriptionTooLong', { max: 500 }));
  expect(changes()).toEqual([]);
});

test('the count is of the trimmed text, which is what is sent', async () => {
  await renderForm();
  await enter('  Kurz.  ');

  expect(await screen.findByText(t('editorial.details.descriptionCount', { count: 5, max: 500 }))).toBeInTheDocument();
});

test('a description the host refuses is refused at the field too', async () => {
  changing = async () => problem(400, 'editorial.invalid-description');
  await renderForm();
  const user = await enter('Eine Beschreibung.');

  await user.click(screen.getByRole('button', { name: t('editorial.details.save') }));

  const said = errorText(
    new ApiError(
      400,
      JSON.stringify({ title: 'Refused', status: 400, detail: 'SERVER WORDS', code: 'editorial.invalid-description' }),
    ),
    'editorial.details.saveFailed',
  );
  expect(await screen.findByRole('alert')).toHaveTextContent(said);
  expect(descriptionField()).toHaveAttribute('aria-invalid', 'true');
});

test('after a save the field holds the trimmed text, though the host held that already', async () => {
  await renderForm();
  const user = await enter('  Hände richtig waschen.  ');

  await user.click(screen.getByRole('button', { name: t('editorial.details.save') }));

  await waitFor(() => expect(notify.success).toHaveBeenCalled());
  await waitFor(() => expect(descriptionField()).toHaveValue('Hände richtig waschen.'));
});

test('while the thumbnail is attached there is no Cancel, and the attach is sent without an abort signal', async () => {
  changing = async (method, url) => {
    if (method === 'POST' && url === `${path}/thumbnail-uploads`) {
      return Response.json(issued);
    }
    return new Promise<Response>(() => undefined);
  };
  await renderForm();
  const user = userEvent.setup();

  await user.upload(thumbnailInput(), fileOfSize('bild.png', 'image/png', 1_000));
  await waitFor(() => expect(FakeXhr.instances.filter((xhr) => xhr.sent)).toHaveLength(1));
  expect(screen.getByRole('button', { name: t('editorial.upload.cancel') })).toBeInTheDocument();
  FakeXhr.only().respond(201);

  await waitFor(() => expect(changes()).toHaveLength(2));
  const [, attach] = changes();
  expect(attach?.[1]?.signal ?? undefined).toBeUndefined();
  await waitFor(() =>
    expect(screen.queryByRole('button', { name: t('editorial.upload.cancel') })).not.toBeInTheDocument(),
  );
});

test('an attach the host refuses reads the version again', async () => {
  changing = async (method, url) => {
    if (method === 'POST' && url === `${path}/thumbnail-uploads`) {
      return Response.json(issued);
    }
    return problem(409, 'editorial.not-a-draft');
  };
  await renderForm();
  const before = reads();
  const user = userEvent.setup();

  await user.upload(thumbnailInput(), fileOfSize('bild.png', 'image/png', 1_000));
  await waitFor(() => expect(FakeXhr.instances.filter((xhr) => xhr.sent)).toHaveLength(1));
  FakeXhr.only().respond(201);

  await waitFor(() => expect(notify.failure).toHaveBeenCalled());
  await waitFor(() => expect(reads()).toBeGreaterThan(before));
});

test('an upload cancelled on its way to storage reads the version again', async () => {
  await renderForm();
  const before = reads();
  const user = userEvent.setup();

  await user.upload(thumbnailInput(), fileOfSize('bild.png', 'image/png', 1_000));
  await waitFor(() => expect(FakeXhr.instances.filter((xhr) => xhr.sent)).toHaveLength(1));
  await user.click(screen.getByRole('button', { name: t('editorial.upload.cancel') }));

  await waitFor(() => expect(reads()).toBeGreaterThan(before));
});

test('a preview that does not load (its URL expired) reads the version again, once', async () => {
  version = { ...version, thumbnailUrl };
  await renderForm();
  const before = reads();
  const preview = screen.getByRole('img', { name: t('editorial.details.thumbnailAlt') });

  await fireEvent.error(preview);
  await waitFor(() => expect(reads()).toBe(before + 1));
  await fireEvent.error(screen.getByRole('img', { name: t('editorial.details.thumbnailAlt') }));

  await expect(waitFor(() => expect(reads()).toBeGreaterThan(before + 1), { timeout: 200 })).rejects.toThrow();
});

test('the file input rests while the thumbnail is removed', async () => {
  version = { ...version, thumbnailUrl };
  changing = async () => new Promise<Response>(() => undefined);
  await renderForm();
  const user = userEvent.setup();

  await user.click(screen.getByRole('button', { name: t('editorial.details.removeThumbnail') }));

  await waitFor(() => expect(thumbnailInput()).toBeDisabled());
});

test('a file the issued limit refuses names that limit', async () => {
  issued = { ...issued, maxBytes: 1_048_576 };
  await renderForm();
  const user = userEvent.setup();

  await user.upload(thumbnailInput(), fileOfSize('bild.png', 'image/png', 1_500_000));

  expect(await screen.findByText(t('editorial.details.thumbnailTooLarge', { max: 1 }))).toBeInTheDocument();
});
