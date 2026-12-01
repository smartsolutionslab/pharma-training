import { render } from '@testing-library/vue';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { defineComponent } from 'vue';
import { t } from '@/i18n';
import { FakeXhr, fileOfSize } from './fakeXhr';
import { useThumbnailUpload } from './useThumbnailUpload';

// A course version's thumbnail on its way to storage (#503): the chapters' way (useChapterUpload), with an image's
// types and limit: a PNG, JPEG or WebP of at most 2 MiB, checked before anything is sent; then an upload URL from the
// host (POST …/thumbnail-uploads {type}), the file checked against what it issued, one PUT to storage with progress, and
// the thumbnail set (PUT …/thumbnail {file}). start answers the blob name once the thumbnail is set, or undefined.
// Its state: idle → requesting → uploading(loaded, total) → attaching → done | cancelled | failed(reason).

const notify = vi.hoisted(() => ({ success: vi.fn(), failure: vi.fn() }));
vi.mock('@/lib/notify', () => ({ notify }));

const host = vi.fn<(input: RequestInfo | URL, init?: RequestInit) => Promise<Response>>();

const versionId = '0198c1a0-0000-7000-8000-0000000000c1';
const path = `/api/editorial/course-versions/${versionId}`;
const blobName = `course-versions/${versionId}/thumbnails/0198c1a0-0000-7000-8000-0000000000f9.png`;
const issued = {
  blobName,
  uploadUrl: `http://127.0.0.1:10000/devstoreaccount1/editorial/${blobName}?sv=2025-01-05&sr=b&sp=c&sig=abc`,
  expiresAt: '2026-12-01T15:15:00+00:00',
  contentType: 'image/png',
  maxBytes: 2_097_152,
};

/** What the host answers PUT …/thumbnail, by default 204. */
let setting: () => Promise<Response>;

beforeEach(() => {
  FakeXhr.reset();
  vi.stubGlobal('XMLHttpRequest', FakeXhr);
  vi.stubGlobal('fetch', host);
  setting = async () => new Response(null, { status: 204 });
  host.mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'http://localhost');
    if (init?.method === 'POST' && url.pathname === `${path}/thumbnail-uploads`) {
      return Response.json(issued);
    }
    if (init?.method === 'PUT' && url.pathname === `${path}/thumbnail`) {
      return setting();
    }
    return new Response('', { status: 404 });
  });
  notify.success.mockReset();
  notify.failure.mockReset();
});

afterEach(() => {
  host.mockReset();
  vi.unstubAllGlobals();
});

function renderUpload() {
  const used: { upload?: ReturnType<typeof useThumbnailUpload> } = {};
  const Upload = defineComponent({
    setup() {
      used.upload = useThumbnailUpload();
      return () => null;
    },
  });
  const { unmount } = render(Upload);
  if (used.upload === undefined) {
    throw new Error('The component did not set up.');
  }
  return { upload: used.upload, unmount };
}

const png = (bytes = 120_000, type = 'image/png') => fileOfSize('bild.png', type, bytes);

/** What was asked of the host, in order. */
const asked = () =>
  host.mock.calls.map(([input, init]) => ({
    method: init?.method ?? 'GET',
    path: new URL(String(input), 'http://localhost').pathname,
    body: init?.body === undefined ? undefined : (JSON.parse(String(init.body)) as unknown),
  }));

/** The PUT to storage, once it went out. */
async function put(): Promise<FakeXhr> {
  await vi.waitFor(() => expect(FakeXhr.instances.filter((xhr) => xhr.sent)).toHaveLength(1));
  return FakeXhr.only();
}

test('it starts idle', () => {
  const { upload } = renderUpload();

  expect(upload.state.value).toEqual({ status: 'idle' });
});

test('a PNG asks for a Png URL, goes to storage as image/png, and is set as the thumbnail', async () => {
  const { upload } = renderUpload();
  const file = png();

  const uploading = upload.start(versionId, file);
  const xhr = await put();
  expect(xhr.url).toBe(issued.uploadUrl);
  expect(xhr.headers).toEqual({ 'x-ms-blob-type': 'BlockBlob', 'content-type': 'image/png' });
  expect(xhr.body).toBe(file);
  xhr.respond(201);

  await expect(uploading).resolves.toBe(blobName);
  expect(asked()).toEqual([
    { method: 'POST', path: `${path}/thumbnail-uploads`, body: { type: 'Png' } },
    { method: 'PUT', path: `${path}/thumbnail`, body: { file: blobName } },
  ]);
  expect(upload.state.value).toEqual({ status: 'done' });
  expect(notify.failure).not.toHaveBeenCalled();
});

test('its progress is the state while it goes to storage', async () => {
  const { upload } = renderUpload();

  void upload.start(versionId, png(120_000));
  const xhr = await put();
  xhr.upload.progress(60_000, 120_000);

  await vi.waitFor(() => expect(upload.state.value).toEqual({ status: 'uploading', loaded: 60_000, total: 120_000 }));
});

// 403 from storage: the SAS expired (15 minutes at most) or does not hold.
test.each([
  ['403 from storage', (xhr: FakeXhr) => xhr.respond(403), 'expired'],
  ['a network error', (xhr: FakeXhr) => xhr.failOnNetwork(), 'network'],
  ['a timeout', (xhr: FakeXhr) => xhr.timeOut(), 'network'],
  ['500 from storage', (xhr: FakeXhr) => xhr.respond(500), 'status'],
] as const)('%s fails as %s, sets no thumbnail and tells the user', async (_case, fail, reason) => {
  const { upload } = renderUpload();

  const uploading = upload.start(versionId, png());
  fail(await put());

  await expect(uploading).resolves.toBeUndefined();
  expect(upload.state.value).toEqual({ status: 'failed', reason });
  expect(asked().filter(({ path: asked }) => asked === `${path}/thumbnail`)).toEqual([]);
  expect(notify.failure).toHaveBeenCalledExactlyOnceWith(t('editorial.upload.failed'));
});

test('the host refusing the stored file fails as refused and says why, by its code', async () => {
  setting = async () =>
    new Response(
      JSON.stringify({
        title: 'Bad Request',
        status: 400,
        detail: 'SERVER WORDS',
        code: 'editorial.thumbnail-not-accepted',
      }),
      { status: 400, headers: { 'Content-Type': 'application/problem+json' } },
    );
  const { upload } = renderUpload();

  const uploading = upload.start(versionId, png());
  (await put()).respond(201);

  await expect(uploading).resolves.toBeUndefined();
  expect(upload.state.value).toEqual({ status: 'failed', reason: 'refused' });
  const said = t('errors.editorial.thumbnail-not-accepted');
  expect(said).not.toBe('errors.editorial.thumbnail-not-accepted');
  expect(notify.failure).toHaveBeenCalledExactlyOnceWith(said);
});

test('cancelling while uploading aborts the PUT and sets no thumbnail', async () => {
  const { upload } = renderUpload();

  const uploading = upload.start(versionId, png());
  const xhr = await put();
  upload.cancel();

  expect(xhr.aborted).toBe(true);
  await expect(uploading).resolves.toBeUndefined();
  expect(upload.state.value).toEqual({ status: 'cancelled' });
  expect(asked()).toHaveLength(1);
  expect(notify.failure).not.toHaveBeenCalled();
});

// Checked before anything is sent: PNG, JPEG or WebP, not empty, at most 2 MiB.
test.each([
  ['a GIF', () => png(1_000, 'image/gif'), 'wrongType'],
  ['an SVG', () => png(1_000, 'image/svg+xml'), 'wrongType'],
  ['image/jpg', () => png(1_000, 'image/jpg'), 'wrongType'],
  ['a PNG of 3 MB', () => png(3_000_000), 'tooLarge'],
  ['a PNG of 2 MiB and a byte', () => png(2_097_153), 'tooLarge'],
  ['an empty PNG', () => png(0), 'empty'],
] as const)('%s is refused before anything is asked or sent', async (_case, file, reason) => {
  const { upload } = renderUpload();

  await expect(upload.start(versionId, file())).resolves.toBeUndefined();

  expect(upload.state.value).toEqual({ status: 'failed', reason });
  expect(host).not.toHaveBeenCalled();
  expect(FakeXhr.instances).toEqual([]);
});

test('a PNG of exactly 2 MiB is not refused', async () => {
  const { upload } = renderUpload();

  void upload.start(versionId, png(2_097_152));

  await put();
});
