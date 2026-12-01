import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { cleanup, render, screen, waitFor } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { type EditorialCourseVersionDto, getGetEditorialCourseVersionsIdQueryKey } from '@/api/generated';
import { t } from '@/i18n';
import CourseDetailsForm from './CourseDetailsForm.vue';

// What is typed while a description is being saved survives the save and the version read again after it (#503,
// cross-model review): only a field still holding what was sent takes the saved, trimmed text.

const notify = vi.hoisted(() => ({ success: vi.fn(), failure: vi.fn() }));
vi.mock('@/lib/notify', () => ({ notify }));

const host = vi.fn<(input: RequestInfo | URL, init?: RequestInit) => Promise<Response>>();
const versionId = '0198c1a0-0000-7000-8000-0000000000c1';
const path = `/api/editorial/course-versions/${versionId}`;

let version: EditorialCourseVersionDto;
/** Answers the pending PUT …/description once the test lets it. */
let answer: () => void = () => undefined;

beforeEach(() => {
  version = {
    id: versionId,
    courseId: '0198c1a0-0000-7000-8000-0000000000d1',
    number: 2,
    title: 'Hygiene in der Apotheke',
    status: 'Draft',
    chapters: [],
    questions: [],
    blueprint: { questions: 10, passingScorePercent: 80, validityMonths: 12 },
    description: 'Alt.',
    thumbnailUrl: null,
  };
  host.mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'http://localhost');
    const method = init?.method ?? 'GET';
    if (method === 'GET' && url.pathname === path) {
      return Response.json(version);
    }
    if (method === 'PUT' && url.pathname === `${path}/description`) {
      const { description } = JSON.parse(String(init?.body)) as { description: string };
      return new Promise<Response>((resolve) => {
        answer = () => {
          version = { ...version, description };
          resolve(new Response(null, { status: 204 }));
        };
      });
    }
    return new Response('', { status: 404 });
  });
  vi.stubGlobal('fetch', host);
  notify.success.mockReset();
  notify.failure.mockReset();
});

afterEach(() => {
  host.mockReset();
  vi.unstubAllGlobals();
});
afterEach(cleanup);

const descriptionField = () => screen.getByRole('textbox', { name: t('editorial.details.description') });
const reads = () => host.mock.calls.filter(([, init]) => (init?.method ?? 'GET') === 'GET').length;

test('what is typed while the save is pending is kept once it and the read after it are done', async () => {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  render(CourseDetailsForm, { props: { versionId }, global: { plugins: [[VueQueryPlugin, { queryClient }]] } });
  await screen.findByRole('heading', { name: t('editorial.details.title') });
  const user = userEvent.setup();
  await user.clear(descriptionField());
  await user.type(descriptionField(), '  Erster Text.  ');

  await user.click(screen.getByRole('button', { name: t('editorial.details.save') }));
  await waitFor(() => expect(host.mock.calls.some(([, init]) => init?.method === 'PUT')).toBe(true));
  await user.type(descriptionField(), 'Mehr.');
  const before = reads();
  answer();

  await waitFor(() => expect(notify.success).toHaveBeenCalled());
  await waitFor(() => expect(reads()).toBeGreaterThan(before));
  await waitFor(() => expect(queryClient.isFetching()).toBe(0));
  expect(descriptionField()).toHaveValue('  Erster Text.  Mehr.');
});

test('a field left as it was sent takes the saved, trimmed text', async () => {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  render(CourseDetailsForm, { props: { versionId }, global: { plugins: [[VueQueryPlugin, { queryClient }]] } });
  await screen.findByRole('heading', { name: t('editorial.details.title') });
  const user = userEvent.setup();
  await user.clear(descriptionField());
  await user.type(descriptionField(), '  Erster Text.  ');

  await user.click(screen.getByRole('button', { name: t('editorial.details.save') }));
  await waitFor(() => expect(host.mock.calls.some(([, init]) => init?.method === 'PUT')).toBe(true));
  answer();

  await waitFor(() => expect(notify.success).toHaveBeenCalled());
  await waitFor(() => expect(descriptionField()).toHaveValue('Erster Text.'));
});

test('typing during a save is kept when the page had read the version before the form mounted', async () => {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  // As on CourseVersionPage: the version is in the cache before the form mounts, and the form reads it no second time.
  queryClient.setQueryData(getGetEditorialCourseVersionsIdQueryKey(versionId), version);
  render(CourseDetailsForm, { props: { versionId }, global: { plugins: [[VueQueryPlugin, { queryClient }]] } });
  expect(descriptionField()).toHaveValue('Alt.');
  const user = userEvent.setup();
  await user.clear(descriptionField());
  await user.type(descriptionField(), 'Erster Text.');

  await user.click(screen.getByRole('button', { name: t('editorial.details.save') }));
  await waitFor(() => expect(host.mock.calls.some(([, init]) => init?.method === 'PUT')).toBe(true));
  await user.type(descriptionField(), ' Mehr.');
  answer();

  await waitFor(() => expect(notify.success).toHaveBeenCalled());
  await waitFor(() => expect(reads()).toBeGreaterThan(0));
  await waitFor(() => expect(queryClient.isFetching()).toBe(0));
  expect(descriptionField()).toHaveValue('Erster Text. Mehr.');
});
