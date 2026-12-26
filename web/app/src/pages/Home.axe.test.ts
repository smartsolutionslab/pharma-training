import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { cleanup, render, screen, waitFor, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest';
import { axe } from 'vitest-axe';
import type { App } from 'vue';
import { createMemoryHistory } from 'vue-router';
import { signedInAsDeveloper } from '@/auth/signedInAsDeveloper';
import { authKey } from '@/auth/useAuth';
import { languages, setLanguage, t } from '@/i18n';
import { createAppRouter } from '@/router';
import * as data from './Home.data';
import Home from './Home.vue';
import { signedInAs } from './homeFixtures';

// The start page's axe check (#614), as a module screen's is generated. It runs whatever the screen's own component test does, so a check skipped
// or commented out there never leaves the screen unchecked. It asks nothing of what the screen shows, only that axe
// finds no violations in it: what the screen does is its own tests'.

// The page renders on its own, without a query client or the host. Each hook of the generated client answers as if its
// request were still on its way or, once the page is shown with data, with its example in the data file: examples, or
// emptyExamples for the page with nothing to show.
const shown = vi.hoisted(() => ({ examples: undefined as Record<string, unknown> | undefined }));
vi.mock('@/api/generated', async (importOriginal) => {
  const { ref } = await import('vue');
  const state = (data: unknown, loading: boolean) => ({
    data: ref(data),
    error: ref(null),
    isLoading: ref(loading),
    isPending: ref(loading),
    isFetching: ref(loading),
    isSuccess: ref(!loading),
    isError: ref(false),
    status: ref(loading ? 'pending' : 'success'),
    refetch: vi.fn(),
    mutate: vi.fn(),
    mutateAsync: vi.fn(),
  });
  const answer = (hook: string) =>
    shown.examples !== undefined && hook in shown.examples
      ? state(shown.examples[hook], false)
      : state(undefined, true);
  // A mutation nobody has triggered is idle, not saving: the page shows as it first does.
  const idle = () => ({
    data: ref(undefined),
    error: ref(null),
    isIdle: ref(true),
    isPending: ref(false),
    isSuccess: ref(false),
    isError: ref(false),
    status: ref('idle'),
    mutate: vi.fn(),
    mutateAsync: vi.fn(),
    reset: vi.fn(),
  });
  const generated = await importOriginal<Record<string, unknown>>();
  const isMutation = (hook: string) => `get${hook.slice('use'.length)}MutationOptions` in generated;
  return Object.fromEntries(
    Object.entries(generated).map(([name, value]) => {
      if (!/^use[A-Z]/.test(name)) {
        return [name, value];
      }
      return [name, isMutation(name) ? idle : () => answer(name)];
    }),
  );
});

const { examples, emptyExamples, assistantRun } = data;

// Whatever else asks the host waits for an answer that never comes.
const never = () => new Promise<Response>(() => undefined);
vi.stubGlobal('fetch', never);
afterEach(() => {
  vi.stubGlobal('fetch', never);
});

/** The assistant's run of the example data, as the host streams it: one server-sent event per AG-UI event. */
const conversation = () =>
  new Response(assistantRun.map((event) => `data: ${JSON.stringify(event)}\n\n`).join(''), {
    headers: { 'Content-Type': 'text/event-stream' },
  });

// Without Vitest's globals, Testing Library does not unmount between tests by itself.
afterEach(cleanup);
afterEach(() => {
  shown.examples = undefined;
});

// The app's other themes: each check runs again in each, switched on as the app switches it before the screen renders.
const themes = [
  {
    name: 'dark',
    // As the theme toggle does: the choice stored, the class on <html>.
    switchOn: () => {
      localStorage.setItem('theme', 'dark');
      document.documentElement.classList.add('dark');
    },
  },
];

afterEach(() => {
  document.documentElement.removeAttribute('class');
  localStorage.clear();
});

// The router is on the start page before it mounts, and the page has rendered when render returns. The page renders for
// the local user developer, signed in, without the sign-in plugin: the check sees the page as the developer does. The
// editor's block, which the developer does not see, is checked as the local user editor sees it.
async function renderPage(as: 'developer' | 'editor' = 'developer') {
  const router = createAppRouter(createMemoryHistory());
  await router.push('/');

  const signedIn =
    as === 'developer' ? signedInAsDeveloper : { install: (app: App) => app.provide(authKey, signedInAs('editor')) };
  const { container } = render(Home, {
    global: {
      plugins: [router, createPinia(), [VueQueryPlugin, { queryClient: new QueryClient() }], signedIn],
    },
  });
  expect(screen.getByRole('heading', { level: 1, name: t('app.name') })).toBeInTheDocument();
  return container;
}

// The check sees what it claims to check: the blocks with their examples, or with nothing to show.
const showsTheBlocks = () => {
  const courses = within(screen.getByRole('region', { name: t('home.myCourses.title') }));
  expect(courses.getAllByRole('listitem')).toHaveLength(
    (examples.useGetComplianceMeAssignments as { items: unknown[] }).items.length,
  );
  expect(within(screen.getByRole('region', { name: t('home.team.title') })).getAllByRole('term')).toHaveLength(2);
};
// The assistant (#617) heads the page once the memberships are known; its conversation streams over AG-UI, outside
// the generated client, and starts empty.
const showsTheAssistant = () =>
  expect(
    within(screen.getByRole('region', { name: t('home.assistant.title') })).getByRole('textbox', {
      name: t('agents.message'),
    }),
  ).toBeInTheDocument();
const showsTheEditorsBlock = () =>
  expect(within(screen.getByRole('region', { name: t('home.editorial.title') })).getAllByRole('listitem')).toHaveLength(
    4,
  );
const showsNothingToShow = () => {
  expect(screen.getByText(t('home.myCourses.empty', { pharmacy: 'Apotheke am Markt' }))).toBeInTheDocument();
  expect(screen.getByText(t('home.team.empty'))).toBeInTheDocument();
};

// Each language in turn: the texts differ, and so may what axe finds in them.
describe.each(languages)('in %s', (language) => {
  beforeEach(() => {
    setLanguage(language, { remember: false });
  });

  test('the start page has no accessibility violations axe can find', async () => {
    const container = await renderPage();

    expect(await axe(container)).toHaveNoViolations();
  });

  test.each(themes)(
    'the start page has no accessibility violations axe can find in the $name theme',
    async ({ switchOn }) => {
      switchOn();
      const container = await renderPage();

      expect(await axe(container)).toHaveNoViolations();
    },
  );

  test('the start page passes axe with its example data', async () => {
    shown.examples = examples;
    const container = await renderPage();
    showsTheBlocks();
    showsTheAssistant();

    expect(await axe(container)).toHaveNoViolations();
  });

  // The conversation itself: a message sent, the run of the example data played back as the host streams it.
  test('the start page passes axe with a conversation with the assistant', async () => {
    shown.examples = examples;
    vi.stubGlobal('fetch', async () => conversation());
    const container = await renderPage();
    await userEvent.type(screen.getByRole('textbox', { name: t('agents.message') }), 'Was ist offen?');
    await userEvent.click(screen.getByRole('button', { name: t('agents.send') }));
    // Finished: the answer is announced to a screen reader, which puts its words on the page a second time.
    const answer = 'Ihnen sind vier Schulungen offen; Hygiene in der Apotheke ist überfällig.';
    await waitFor(() =>
      expect(screen.getByRole('status')).toHaveTextContent(t('agents.answered', { agent: 'assistant', answer })),
    );
    const messages = screen.getByRole('list', { name: t('agents.messages') });
    expect(within(messages).getByText(answer)).toBeInTheDocument();

    expect(await axe(container)).toHaveNoViolations();
  });

  test.each(themes)('the start page passes axe with its example data in the $name theme', async ({ switchOn }) => {
    shown.examples = examples;
    switchOn();
    const container = await renderPage();
    showsTheBlocks();

    expect(await axe(container)).toHaveNoViolations();
  });

  test('the start page passes axe with its example data as the editor sees it', async () => {
    shown.examples = examples;
    const container = await renderPage('editor');
    showsTheEditorsBlock();

    expect(await axe(container)).toHaveNoViolations();
  });

  test('the start page passes axe when it has nothing to show', async () => {
    shown.examples = emptyExamples;
    const container = await renderPage();
    showsNothingToShow();

    expect(await axe(container)).toHaveNoViolations();
  });

  test.each(themes)(
    'the start page passes axe when it has nothing to show in the $name theme',
    async ({ switchOn }) => {
      shown.examples = emptyExamples;
      switchOn();
      const container = await renderPage();
      showsNothingToShow();

      expect(await axe(container)).toHaveNoViolations();
    },
  );
});
