import { render } from '@testing-library/vue';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { defineComponent } from 'vue';
import { FakeXhr, fileOfSize } from './fakeXhr';
import { useThumbnailUpload } from './useThumbnailUpload';

// Setting the thumbnail (PUT …/thumbnail) may already be committed when the editor cancels: from the moment storage
// has the file, the upload is no longer cancellable, and the attach goes out without an abort signal (#503 review).

const notify = vi.hoisted(() => ({ success: vi.fn(), failure: vi.fn() }));
vi.mock('@/lib/notify', () => ({ notify }));

const host = vi.fn<(input: RequestInfo | URL, init?: RequestInit) => Promise<Response>>();
const versionId = '0198c1a0-0000-7000-8000-0000000000c1';
const path = `/api/editorial/course-versions/${versionId}`;
const blobName = `course-versions/${versionId}/thumbnails/0198c1a0-0000-7000-8000-0000000000f9.png`;
let attached: (response: Response) => void = () => undefined;

beforeEach(() => {
  FakeXhr.reset();
  vi.stubGlobal('XMLHttpRequest', FakeXhr);
  vi.stubGlobal('fetch', host);
  host.mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'http://localhost');
    if (init?.method === 'POST' && url.pathname === `${path}/thumbnail-uploads`) {
      return Response.json({
        blobName,
        uploadUrl: `http://127.0.0.1:10000/devstoreaccount1/editorial/${blobName}?sp=c&sig=abc`,
        expiresAt: '2026-12-01T15:15:00+00:00',
        contentType: 'image/png',
        maxBytes: 2_097_152,
      });
    }
    return new Promise<Response>((resolve) => {
      attached = resolve;
    });
  });
});

afterEach(() => {
  host.mockReset();
  vi.unstubAllGlobals();
});

test('cancelling while the thumbnail is attached aborts nothing, and the attach completes', async () => {
  const used: { upload?: ReturnType<typeof useThumbnailUpload> } = {};
  render(
    defineComponent({
      setup() {
        used.upload = useThumbnailUpload();
        return () => null;
      },
    }),
  );
  const upload = used.upload;
  if (upload === undefined) {
    throw new Error('The component did not set up.');
  }

  const uploading = upload.start(versionId, fileOfSize('bild.png', 'image/png', 1_000));
  await vi.waitFor(() => expect(FakeXhr.instances.filter((xhr) => xhr.sent)).toHaveLength(1));
  FakeXhr.only().respond(201);
  await vi.waitFor(() => expect(host).toHaveBeenCalledTimes(2));
  expect(upload.state.value).toEqual({ status: 'attaching' });

  upload.cancel();
  expect(host.mock.calls[1]?.[1]?.signal ?? undefined).toBeUndefined();
  attached(new Response(null, { status: 204 }));

  await expect(uploading).resolves.toBe(blobName);
  expect(upload.state.value).toEqual({ status: 'done' });
});
