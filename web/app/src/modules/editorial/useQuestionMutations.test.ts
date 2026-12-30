import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { cleanup, render } from '@testing-library/vue';
import { afterEach, describe, expect, test, vi } from 'vitest';
import { defineComponent, ref } from 'vue';
import { type EditorialQuestionRequest, getGetEditorialCourseVersionsIdQueryKey } from '@/api/generated';
import { introduction, refusal, versionId, versionOf } from './courseTestFixtures';
import { useQuestionMutations } from './useQuestionMutations';

// Adding, replacing and deleting a question of a version, through the generated client (#25, S5). Each answers ok or
// a failure carrying the error the call rejected with, which the page turns into text by its code (#147, errorText),
// and afterwards the version is stale, also after a refusal: a 409 (NotADraft) means the page shows something that is
// no longer so.
const host = vi.fn<(input: RequestInfo | URL, init?: RequestInit) => Promise<Response>>();
vi.stubGlobal('fetch', host);
afterEach(() => host.mockReset());
afterEach(cleanup);

const questionId = '0198c1a0-0000-7000-8000-0000000000a1';
const versionKey = getGetEditorialCourseVersionsIdQueryKey(versionId);

const request: EditorialQuestionRequest = {
  chapterId: introduction.id,
  text: 'Wie lange waschen Sie die Hände?',
  type: 'SingleChoice',
  options: [
    { text: '30 Sekunden', correct: true },
    { text: '5 Sekunden', correct: false },
  ],
};

type Mutations = ReturnType<typeof useQuestionMutations>;

// A query client of its own per test, holding the version; it does not retry, so a failure shows at once.
function renderMutations() {
  const used: { mutations?: Mutations } = {};
  const Host = defineComponent({
    setup() {
      used.mutations = useQuestionMutations(versionId);
      return () => null;
    },
  });
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  queryClient.setQueryData(versionKey, { ...versionOf(), id: versionId, questions: [] });
  render(Host, { global: { plugins: [[VueQueryPlugin, { queryClient }]] } });
  if (used.mutations === undefined) {
    throw new Error('The component did not set up.');
  }
  return { mutations: used.mutations, queryClient };
}

const sent = () =>
  host.mock.calls.map(([input, init]) => ({
    url: String(input),
    method: init?.method,
    body: init?.body === undefined ? undefined : (JSON.parse(String(init.body)) as unknown),
  }));

const questionsUrl = `/api/editorial/course-versions/${versionId}/questions`;

test('adding posts the question to the version and marks the version stale', async () => {
  host.mockImplementation(async () => Response.json(questionId, { status: 201 }));
  const { mutations, queryClient } = renderMutations();

  await expect(mutations.add(request)).resolves.toEqual({ ok: true });

  expect(sent()).toEqual([{ url: questionsUrl, method: 'POST', body: request }]);
  expect(queryClient.getQueryState(versionKey)?.isInvalidated).toBe(true);
});

test('replacing puts the question in its place and marks the version stale', async () => {
  host.mockImplementation(async () => Response.json({ value: null }));
  const { mutations, queryClient } = renderMutations();

  await expect(mutations.replace(questionId, request)).resolves.toEqual({ ok: true });

  expect(sent()).toEqual([{ url: `${questionsUrl}/${questionId}`, method: 'PUT', body: request }]);
  expect(queryClient.getQueryState(versionKey)?.isInvalidated).toBe(true);
});

test('deleting deletes the question and marks the version stale', async () => {
  host.mockImplementation(async () => Response.json({ value: null }));
  const { mutations, queryClient } = renderMutations();

  await expect(mutations.remove(questionId)).resolves.toEqual({ ok: true });

  expect(sent()).toEqual([{ url: `${questionsUrl}/${questionId}`, method: 'DELETE', body: undefined }]);
  expect(queryClient.getQueryState(versionKey)?.isInvalidated).toBe(true);
});

const changes: [string, (mutations: Mutations) => Promise<unknown>][] = [
  ['adding', (mutations) => mutations.add(request)],
  ['replacing', (mutations) => mutations.replace(questionId, request)],
  ['deleting', (mutations) => mutations.remove(questionId)],
];

test.each(changes)(
  "%s refused with a module's 409 answers the refusal with its code; every change reloads the version, also after a refusal",
  async (_change, change) => {
    host.mockImplementation(async () => refusal(409, 'editorial.not-a-draft', 'SERVER WORDS'));
    const { mutations, queryClient } = renderMutations();

    await expect(change(mutations)).resolves.toEqual({
      ok: false,
      error: expect.objectContaining({ status: 409, failureCode: 'editorial.not-a-draft' }),
    });
    expect(queryClient.getQueryState(versionKey)?.isInvalidated).toBe(true);
  },
);

test.each(changes)(
  '%s the host cannot do answers a failure with its error, without a code',
  async (_change, change) => {
    host.mockImplementation(async () => new Response('', { status: 500 }));
    const { mutations, queryClient } = renderMutations();

    await expect(change(mutations)).resolves.toEqual({
      ok: false,
      error: expect.objectContaining({ status: 500, failureCode: undefined }),
    });
    expect(queryClient.getQueryState(versionKey)?.isInvalidated).toBe(true);
  },
);

test.each(changes)('%s that never reached the host answers a failure', async (_change, change) => {
  host.mockImplementation(async () => {
    throw new TypeError('Failed to fetch');
  });
  const { mutations, queryClient } = renderMutations();

  await expect(change(mutations)).resolves.toEqual({ ok: false, error: expect.any(TypeError) });
  expect(queryClient.getQueryState(versionKey)?.isInvalidated).toBe(true);
});

describe('approving', () => {
  test('approving posts to the question’s approve, without a body, and marks the version stale', async () => {
    host.mockImplementation(async () => Response.json({ value: null }));
    const { mutations, queryClient } = renderMutations();

    await expect(mutations.approve(questionId)).resolves.toEqual({ ok: true });

    expect(sent()).toEqual([{ url: `${questionsUrl}/${questionId}/approve`, method: 'POST', body: undefined }]);
    expect(queryClient.getQueryState(versionKey)?.isInvalidated).toBe(true);
  });

  test.each([
    [422, 'editorial.too-few-options'],
    [422, 'editorial.multiple-choice-a-correct'],
    [409, 'editorial.question-already-approved'],
  ])(
    'approving refused with %i %s answers the refusal with its code and marks the version stale',
    async (status, code) => {
      host.mockImplementation(async () => refusal(status, code, 'SERVER WORDS'));
      const { mutations, queryClient } = renderMutations();

      await expect(mutations.approve(questionId)).resolves.toEqual({
        ok: false,
        error: expect.objectContaining({ status, failureCode: code }),
      });
      expect(queryClient.getQueryState(versionKey)?.isInvalidated).toBe(true);
    },
  );

  test('approving the host cannot do answers a failure with its error, without a code', async () => {
    host.mockImplementation(async () => new Response('', { status: 500 }));
    const { mutations, queryClient } = renderMutations();

    await expect(mutations.approve(questionId)).resolves.toEqual({
      ok: false,
      error: expect.objectContaining({ status: 500, failureCode: undefined }),
    });
    expect(queryClient.getQueryState(versionKey)?.isInvalidated).toBe(true);
  });
});

// The version a change was made to is the one marked stale, also when the page's version changed while it ran (the
// route's id changing mid-flight, #25 review round 2): the id is taken when the change is called.
const otherVersionId = '0198c1a0-0000-7000-8000-0000000000c2';
const otherVersionKey = getGetEditorialCourseVersionsIdQueryKey(otherVersionId);

const pendingChanges: [string, (mutations: Mutations) => Promise<unknown>][] = [
  ...changes,
  ['approving', (mutations) => mutations.approve(questionId)],
];

test.each(pendingChanges)(
  '%s marks stale the version it was called for, though the version changed while it ran',
  async (_change, change) => {
    let answer: (response: Response) => void = () => undefined;
    host.mockImplementation(
      () =>
        new Promise<Response>((resolve) => {
          answer = resolve;
        }),
    );
    const id = ref(versionId);
    const used: { mutations?: Mutations } = {};
    const Host = defineComponent({
      setup() {
        used.mutations = useQuestionMutations(id);
        return () => null;
      },
    });
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
    queryClient.setQueryData(versionKey, { ...versionOf(), id: versionId, questions: [] });
    queryClient.setQueryData(otherVersionKey, { ...versionOf(), id: otherVersionId, questions: [] });
    render(Host, { global: { plugins: [[VueQueryPlugin, { queryClient }]] } });
    if (used.mutations === undefined) {
      throw new Error('The component did not set up.');
    }

    const settled = change(used.mutations);
    await vi.waitFor(() => expect(host).toHaveBeenCalledOnce());
    expect(String(host.mock.calls[0]?.[0])).toContain(versionId);
    id.value = otherVersionId;
    answer(Response.json({ value: null }));
    await settled;

    await vi.waitFor(() => expect(queryClient.getQueryState(versionKey)?.isInvalidated).toBe(true));
    expect(queryClient.getQueryState(otherVersionKey)?.isInvalidated).toBe(false);
  },
);
