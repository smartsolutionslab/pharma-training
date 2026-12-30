import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { cleanup, render } from '@testing-library/vue';
import { afterEach, expect, test, vi } from 'vitest';
import { defineComponent, ref } from 'vue';
import { getGetEditorialCourseVersionsIdQueryKey } from '@/api/generated';
import { versionOf } from './courseTestFixtures';
import { useCourseDetails } from './useCourseDetails';

// Changing a version's details marks the version it changed stale, even when the page shows another version by the
// time the host answers (#690).
const host = vi.fn<(input: RequestInfo | URL, init?: RequestInit) => Promise<Response>>();
vi.stubGlobal('fetch', host);
afterEach(() => host.mockReset());
// Without Vitest's globals, Testing Library does not unmount between tests by itself.
afterEach(cleanup);

const versionId = '0198c1a0-0000-7000-8000-0000000000c1';
const otherId = '0198c1a0-0000-7000-8000-0000000000c2';
const versionKey = getGetEditorialCourseVersionsIdQueryKey(versionId);
const otherKey = getGetEditorialCourseVersionsIdQueryKey(otherId);

test('a description answered after the page moved to another version marks the described one stale, not the shown one', async () => {
  let answer: (response: Response) => void = () => undefined;
  host.mockImplementation(() => new Promise<Response>((resolve) => (answer = resolve)));
  const shown = ref(versionId);
  const used: { details?: ReturnType<typeof useCourseDetails> } = {};
  const Details = defineComponent({
    setup() {
      used.details = useCourseDetails(shown);
      return () => null;
    },
  });
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  queryClient.setQueryData(versionKey, { ...versionOf(), id: versionId });
  queryClient.setQueryData(otherKey, { ...versionOf(), id: otherId });
  render(Details, { global: { plugins: [[VueQueryPlugin, { queryClient }]] } });
  if (used.details === undefined) {
    throw new Error('The component did not set up.');
  }

  const describing = used.details.describe('Was die Apotheke täglich für saubere Hände tut.');
  await vi.waitFor(() => expect(host).toHaveBeenCalledOnce());
  shown.value = otherId;
  answer(new Response(null, { status: 204 }));

  await expect(describing).resolves.toEqual({ ok: true });
  expect(String(host.mock.calls[0]?.[0])).toBe(`/api/editorial/course-versions/${versionId}/description`);
  expect(queryClient.getQueryState(versionKey)?.isInvalidated).toBe(true);
  expect(queryClient.getQueryState(otherKey)?.isInvalidated).toBe(false);
});
