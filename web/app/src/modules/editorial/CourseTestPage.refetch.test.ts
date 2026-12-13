import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { cleanup, render, screen, waitFor, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { createMemoryHistory } from 'vue-router';
import { type EditorialCourseVersionDto, getGetEditorialCourseVersionsIdQueryKey } from '@/api/generated';
import { t } from '@/i18n';
import { createAppRouter } from '@/router';
import CourseTestPage from './CourseTestPage.vue';
import { versionId, versionOf } from './courseTestFixtures';

// The version read again in the background (after a change, on focus) may fail while the page shows it. TanStack Query
// keeps the data it had then (isError is true, data is still there): the page keeps it too, and an open dialog with it.

const host = vi.fn<(input: RequestInfo | URL, init?: RequestInit) => Promise<Response>>();
vi.stubGlobal('fetch', host);

let version: EditorialCourseVersionDto;
let reading: () => Promise<Response>;

beforeEach(() => {
  version = versionOf('Draft');
  reading = async () => Response.json(version);
  host.mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'http://localhost');
    if ((init?.method ?? 'GET') === 'GET' && url.pathname === `/api/editorial/course-versions/${versionId}`) {
      return reading();
    }
    return new Response('', { status: 404 });
  });
});
afterEach(() => host.mockReset());
afterEach(cleanup);

async function renderPage() {
  const router = createAppRouter(createMemoryHistory());
  await router.push(`/editorial/versions/${versionId}/test`);
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  render(CourseTestPage, { global: { plugins: [router, [VueQueryPlugin, { queryClient }]] } });
  await screen.findByRole('heading', { level: 1, name: heading() });
  return queryClient;
}

const heading = () => t('editorial.test.heading', { title: version.title });

test('a version read again in the background that fails keeps the page, and the question dialog open on it', async () => {
  const user = userEvent.setup();
  const queryClient = await renderPage();
  await user.click(screen.getByRole('button', { name: t('editorial.test.questions.add') }));
  const dialog = within(await screen.findByRole('dialog', { name: t('editorial.test.questionForm.addTitle') }));
  const text = dialog.getByRole('textbox', { name: t('editorial.test.questionForm.text') });
  await user.click(text);
  await user.paste('Wie warm ist das Wasser?');
  reading = async () => new Response('', { status: 500 });
  const key = getGetEditorialCourseVersionsIdQueryKey(versionId);

  await queryClient.invalidateQueries({ queryKey: key });
  await waitFor(() => expect(queryClient.getQueryState(key)?.status).toBe('error'));

  expect(screen.queryByText(t('editorial.version.loadFailed'))).not.toBeInTheDocument();
  // The open dialog is modal: the page behind it is hidden from the accessibility tree, but still there.
  expect(screen.getByRole('heading', { level: 1, name: heading(), hidden: true })).toBeInTheDocument();
  expect(screen.getByRole('dialog', { name: t('editorial.test.questionForm.addTitle') })).toBeInTheDocument();
  expect(screen.getByRole('textbox', { name: t('editorial.test.questionForm.text') })).toHaveValue(
    'Wie warm ist das Wasser?',
  );
});
