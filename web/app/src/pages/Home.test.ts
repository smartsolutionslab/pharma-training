import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { cleanup, render, screen, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { createPinia } from 'pinia';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { createMemoryHistory } from 'vue-router';
import type { MyPharmacyDto, PagedResultOfMyPharmacyDto } from '@/api/generated';
import { authKey } from '@/auth/useAuth';
import { setLanguage, t } from '@/i18n';
import { createAppRouter } from '@/router';
import Home from './Home.vue';
import {
  answering,
  dom as employeeOfDom,
  type Fetch,
  type HomeHost,
  homeHost,
  type LocalUser,
  markt as managerOfMarkt,
  matrixOf,
  signedInAs,
} from './homeFixtures';

// GET /organisation/pharmacies/mine as useMyPharmacies answers it: TanStack Query's refs, which a test sets.
const pharmacies = await vi.hoisted(async () => {
  const { ref } = await import('vue');
  return {
    data: ref<PagedResultOfMyPharmacyDto | undefined>(undefined),
    isPending: ref(true),
    isError: ref(false),
    refetch: vi.fn(),
  };
});
vi.mock('@/shell/useMyPharmacies', () => ({ useMyPharmacies: () => pharmacies }));

const markt: MyPharmacyDto = {
  id: '0198c1a0-0000-7000-8000-0000000000a1',
  name: 'Apotheke am Markt',
  membershipId: '0198c1a0-0000-7000-8000-0000000000b1',
  role: 'Manager',
  jobFunction: 'Pharmacist',
  canManageMembers: true,
  canAssignCourses: true,
};
const dom: MyPharmacyDto = {
  id: '0198c1a0-0000-7000-8000-0000000000a2',
  name: 'Apotheke am Dom',
  membershipId: '0198c1a0-0000-7000-8000-0000000000b2',
  role: 'Employee',
  jobFunction: 'Pta',
  canManageMembers: false,
  canAssignCourses: false,
};

function answer(items: MyPharmacyDto[]) {
  pharmacies.data.value = { items, totalCount: items.length, page: 1, pageSize: 100 };
  pharmacies.isPending.value = false;
  pharmacies.isError.value = false;
}

// The host the role blocks ask (#614): what it answers a test sets in host.
const fetch = vi.fn<Fetch>();
vi.stubGlobal('fetch', fetch);
let host: HomeHost;

beforeEach(() => {
  host = homeHost();
  fetch.mockImplementation(answering(host));
  localStorage.clear();
  pharmacies.data.value = undefined;
  pharmacies.isPending.value = true;
  pharmacies.isError.value = false;
});
afterEach(() => {
  cleanup();
  localStorage.clear();
});

let router = createAppRouter(createMemoryHistory());
/** The start page for a local user of the realm, signed in: the developer unless a test names another. */
const renderHome = (user: LocalUser = 'developer') => {
  router = createAppRouter(createMemoryHistory());
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(Home, {
    global: {
      plugins: [router, createPinia(), [VueQueryPlugin, { queryClient }]],
      provide: { [authKey]: signedInAs(user) },
    },
  });
};

const prompt = () => screen.queryByRole('heading', { name: t('home.choosePharmacy') });

test('with several pharmacies and none chosen the start page asks the user to choose one', async () => {
  const user = userEvent.setup();
  answer([markt, dom]);
  renderHome();

  // A section labelled by its heading, so a screen reader lists it as a region.
  const choices = within(await screen.findByRole('region', { name: t('home.choosePharmacy') }));
  expect(choices.getByRole('heading', { name: t('home.choosePharmacy') })).toBeInTheDocument();
  expect(choices.getAllByRole('button').map((button) => button.textContent.trim())).toEqual([
    expect.stringContaining('Apotheke am Markt'),
    expect.stringContaining('Apotheke am Dom'),
  ]);
  // Each with the role it has there, as the glossary names it.
  expect(choices.getByRole('button', { name: /Apotheke am Markt/ })).toHaveTextContent(
    t('glossary.membershipRole.Manager'),
  );
  expect(choices.getByRole('button', { name: /Apotheke am Dom/ })).toHaveTextContent(
    t('glossary.membershipRole.Employee'),
  );

  await user.click(choices.getByRole('button', { name: /Apotheke am Dom/ }));

  await vi.waitFor(() => expect(prompt()).not.toBeInTheDocument());
  expect(localStorage.getItem('pharmacy')).toBe(dom.id);
  expect(screen.getByRole('heading', { name: t('app.name'), level: 1 })).toBeInTheDocument();
});

// The prompt is there only while the user has several pharmacies and none chosen; it asks nothing otherwise.
test('the start page stops asking once the memberships no longer call for a choice', async () => {
  answer([markt, dom]);
  renderHome();
  expect(await screen.findByRole('heading', { name: t('home.choosePharmacy') })).toBeInTheDocument();

  answer([dom]);
  await vi.waitFor(() => expect(prompt()).not.toBeInTheDocument());

  answer([markt, dom]);
  expect(await screen.findByRole('heading', { name: t('home.choosePharmacy') })).toBeInTheDocument();
  answer([]);
  await vi.waitFor(() => expect(prompt()).not.toBeInTheDocument());

  answer([markt, dom]);
  expect(await screen.findByRole('heading', { name: t('home.choosePharmacy') })).toBeInTheDocument();
  pharmacies.data.value = undefined;
  pharmacies.isPending.value = true;
  await vi.waitFor(() => expect(prompt()).not.toBeInTheDocument());
});

test('a pharmacy chosen on an earlier visit is not asked for again, where a visit without one is', async () => {
  answer([markt, dom]);
  localStorage.setItem('pharmacy', markt.id);
  const chosen = renderHome();
  localStorage.removeItem('pharmacy');
  const unchosen = renderHome();

  expect(
    await within(unchosen.container as HTMLElement).findByRole('heading', { name: t('home.choosePharmacy') }),
  ).toBeInTheDocument();
  expect(
    within(chosen.container as HTMLElement).queryByRole('heading', { name: t('home.choosePharmacy') }),
  ).not.toBeInTheDocument();
});

// The chosen button goes away with the prompt; focus moves to the page's heading rather than falling to the body.
test('after choosing a pharmacy the focus is on the start page heading, not lost', async () => {
  const user = userEvent.setup();
  answer([markt, dom]);
  renderHome();
  const choices = within(await screen.findByRole('region', { name: t('home.choosePharmacy') }));

  await user.click(choices.getByRole('button', { name: /Apotheke am Markt/ }));

  await vi.waitFor(() => expect(prompt()).not.toBeInTheDocument());
  await vi.waitFor(() => expect(screen.getByRole('heading', { name: t('app.name'), level: 1 })).toHaveFocus());
  expect(document.activeElement).not.toBe(document.body);
});

const noPharmacy = () => screen.queryByRole('region', { name: t('home.noPharmacy.title') });

// A user who belongs to no pharmacy learns the two ways in: registering their own, or an invitation from its manager.
test('a user of no pharmacy is led to register one, or to ask for an invitation', async () => {
  const user = userEvent.setup();
  answer([]);
  renderHome();

  const section = within(await screen.findByRole('region', { name: t('home.noPharmacy.title') }));
  expect(section.getByRole('heading', { name: t('home.noPharmacy.title') })).toBeInTheDocument();
  expect(section.getByText(t('home.noPharmacy.text'))).toBeInTheDocument();
  const link = section.getByRole('link', { name: t('shell.pharmacy.register') });
  expect(link).toHaveAttribute('href', '/organisation/register');

  await user.click(link);

  await vi.waitFor(() => expect(router.currentRoute.value.path).toBe('/organisation/register'));
});

// Until the memberships are known to be none (still loading, failed to load, or some), nobody is told they have none.
test.each([
  ['load', () => undefined],
  [
    'could not be loaded',
    () => {
      pharmacies.isPending.value = false;
      pharmacies.isError.value = true;
    },
  ],
  ['are one pharmacy', () => answer([dom])],
  ['are several pharmacies', () => answer([markt, dom])],
])('while the memberships %s the start page does not say there are none, until there are', async (_, before) => {
  before();
  renderHome();
  expect(noPharmacy()).not.toBeInTheDocument();
  expect(screen.queryByRole('link', { name: t('shell.pharmacy.register') })).not.toBeInTheDocument();

  answer([]);

  expect(await screen.findByRole('region', { name: t('home.noPharmacy.title') })).toBeInTheDocument();
});

test('the start page speaks German by default', async () => {
  answer([markt, dom]);
  const { unmount } = renderHome();

  const choices = within(await screen.findByRole('region', { name: 'Wählen Sie Ihre Apotheke' }));
  expect(choices.getByRole('button', { name: /Apotheke am Markt/ })).toHaveTextContent('Apothekenleiter');
  expect(choices.getByRole('button', { name: /Apotheke am Dom/ })).toHaveTextContent('Mitarbeiter');
  unmount();

  answer([]);
  renderHome();
  const section = within(await screen.findByRole('region', { name: 'Noch keine Apotheke' }));
  expect(
    section.getByText(
      'Sie sind noch in keiner Apotheke Mitglied. Registrieren Sie Ihre Apotheke, oder bitten Sie deren Apothekenleiter um eine Einladung.',
    ),
  ).toBeInTheDocument();
  expect(section.getByRole('link', { name: 'Apotheke registrieren' })).toHaveAttribute(
    'href',
    '/organisation/register',
  );
});

test('in English the start page asks for a pharmacy in English and names the roles as the glossary does', async () => {
  setLanguage('en-GB', { remember: false });
  answer([markt, dom]);
  renderHome();

  const choices = within(await screen.findByRole('region', { name: 'Choose your pharmacy' }));
  expect(choices.getByRole('button', { name: /Apotheke am Markt/ })).toHaveTextContent('Pharmacy manager');
  expect(choices.getByRole('button', { name: /Apotheke am Dom/ })).toHaveTextContent('Employee');
});

// The start page by role (#614): each block for the audience its links lead to (src/modules/*/routes.ts), as the shell
// decides it (canReach). A member of the chosen pharmacy is the employees' audience; one who may manage it the
// managers' too; the realm role editor the editors'. Hiding is a convenience: the host's policies decide.

const myCoursesBlock = () => screen.queryByRole('region', { name: t('home.myCourses.title') });
const teamBlock = () => screen.queryByRole('region', { name: t('home.team.title') });
const editorialBlock = () => screen.queryByRole('region', { name: t('home.editorial.title') });

/** The figure a block shows under a term of its description list. */
function figureOf(block: HTMLElement, term: string): string {
  const shown = within(block)
    .getAllByRole('term')
    .find((each) => each.textContent.trim() === term)?.parentElement;
  expect(shown, `the block shows ${term}`).toBeDefined();
  return within(shown as HTMLElement)
    .getByRole('definition')
    .textContent.trim();
}

const requested = (path: string) =>
  fetch.mock.calls.some(([input]) => new URL(String(input), 'http://localhost').pathname.startsWith(path));

test('employee-a sees their open courses, overdue first, each with its deadline, and nothing of a manager or editor', async () => {
  answer([employeeOfDom]);
  renderHome('employee-a');

  const block = within(await screen.findByRole('region', { name: t('home.myCourses.title') }));
  await vi.waitFor(() => expect(block.getAllByRole('listitem')).toHaveLength(3));
  const items = block.getAllByRole('listitem');
  expect(items.map((item) => within(item).getByRole('heading', { level: 3 }).textContent.trim())).toEqual([
    'Hygiene in der Apotheke',
    'Notfallmanagement',
    'Arzneimittelsicherheit',
  ]);
  expect(items[0]).toHaveTextContent('Überfällig');
  expect(items[0]).toHaveTextContent('War fällig am 20.11.2026');
  expect(items[1]).toHaveTextContent('Fällig am 15.12.2026');
  expect(items[2]).toHaveTextContent('Fällig am 10.01.2027');
  expect(block.getByText('3 offene Schulungen')).toBeInTheDocument();
  expect(block.getByRole('link', { name: 'Meine Schulungen' })).toHaveAttribute('href', '/learning');
  // Tests are opened from a course; Assessment has no page of its own, so the block offers no second way to the same page.
  expect(block.queryByRole('link', { name: 'Tests' })).not.toBeInTheDocument();

  expect(teamBlock()).not.toBeInTheDocument();
  expect(editorialBlock()).not.toBeInTheDocument();
  expect(requested('/api/compliance/pharmacies/')).toBe(false);
  expect(requested('/api/editorial/')).toBe(false);
  const asked = fetch.mock.calls.map(([input]) => new URL(String(input), 'http://localhost'));
  expect(asked.find((url) => url.pathname === '/api/compliance/me/assignments')?.searchParams.get('pharmacyId')).toBe(
    employeeOfDom.id,
  );
});

test('the developer, a manager, sees the team matrix in figures with links to assign, the matrix and the members', async () => {
  answer([managerOfMarkt]);
  renderHome('developer');

  const block = await screen.findByRole('region', { name: t('home.team.title') });
  await vi.waitFor(() => expect(figureOf(block, 'Offene Pflichtschulungen')).toBe('3'));
  expect(figureOf(block, 'Davon überfällig')).toBe('1');
  const links = within(block);
  expect(links.getByRole('link', { name: 'Schulungskatalog' })).toHaveAttribute('href', '/catalog');
  expect(links.getByRole('link', { name: 'Team-Matrix' })).toHaveAttribute('href', '/compliance');
  expect(links.getByRole('link', { name: 'Mitglieder' })).toHaveAttribute('href', '/organisation');
  const asked = fetch.mock.calls
    .map(([input]) => new URL(String(input), 'http://localhost'))
    .find((url) => url.pathname.endsWith('/matrix'));
  expect(asked?.pathname).toBe(`/api/compliance/pharmacies/${managerOfMarkt.id}/matrix`);

  // A manager is a member of the pharmacy too, and has courses of their own: the employees' block is theirs as well.
  expect(myCoursesBlock()).toBeInTheDocument();
  expect(editorialBlock()).not.toBeInTheDocument();
  expect(requested('/api/editorial/')).toBe(false);
});

test('the editor sees the drafts and the versions awaiting review or release, and nothing of a pharmacy', async () => {
  answer([]);
  renderHome('editor');

  const block = within(await screen.findByRole('region', { name: t('home.editorial.title') }));
  const drafts = within(await block.findByRole('region', { name: '2 Entwürfe' }));
  expect(drafts.getByRole('link', { name: /Kennzeichnung von Rezepturen/ })).toHaveAttribute(
    'href',
    '/editorial/versions/0198c1a0-0000-7000-8000-0000000000f1',
  );
  expect(drafts.getByRole('link', { name: /Lagerung von Impfstoffen/ })).toBeInTheDocument();
  const waiting = within(block.getByRole('region', { name: 'Eine wartet auf Prüfung oder Freigabe' }));
  expect(waiting.getByRole('link', { name: /Datenschutz in der Offizin/ })).toHaveAttribute(
    'href',
    '/editorial/versions/0198c1a0-0000-7000-8000-0000000000f3',
  );
  expect(block.getByRole('link', { name: 'Redaktion' })).toHaveAttribute('href', '/editorial');

  expect(myCoursesBlock()).not.toBeInTheDocument();
  expect(teamBlock()).not.toBeInTheDocument();
  expect(requested('/api/compliance/')).toBe(false);
});

test('the visitor, of no pharmacy and no role, sees no block', async () => {
  answer([]);
  renderHome('visitor');

  expect(await screen.findByRole('region', { name: t('home.noPharmacy.title') })).toBeInTheDocument();
  expect(myCoursesBlock()).not.toBeInTheDocument();
  expect(teamBlock()).not.toBeInTheDocument();
  expect(editorialBlock()).not.toBeInTheDocument();
  expect(fetch).not.toHaveBeenCalled();
});

test('while the host has not answered, each block is busy and shows skeletons in its place', async () => {
  host.answers = false;
  answer([managerOfMarkt]);
  renderHome('developer');

  for (const name of [t('home.myCourses.title'), t('home.team.title')]) {
    const block = await screen.findByRole('region', { name });
    expect(block).toHaveAttribute('aria-busy', 'true');
    expect(block.querySelectorAll('[data-slot="skeleton"]').length).toBeGreaterThan(0);
    expect(block.querySelector('[data-slot="empty-state"]')).toBeNull();
  }
  cleanup();

  answer([]);
  renderHome('editor');
  const block = await screen.findByRole('region', { name: t('home.editorial.title') });
  expect(block).toHaveAttribute('aria-busy', 'true');
  expect(block.querySelectorAll('[data-slot="skeleton"]').length).toBeGreaterThan(0);
});

// #692: a manager who may manage the members but not assign courses sees the team's state, but no action the host would
// refuse. The backend's policy decides (canAssignCourses), the page only follows it.
test('a manager without the capability to assign courses is not offered to assign one', async () => {
  host.matrix = matrixOf(0, 0, 0);
  answer([{ ...managerOfMarkt, canAssignCourses: false }]);
  renderHome('developer');

  const team = within(await screen.findByRole('region', { name: t('home.team.title') }));
  expect(await team.findByText('Ihrem Team ist noch keine Pflichtschulung zugewiesen.')).toBeInTheDocument();
  expect(team.queryByRole('link', { name: 'Schulung zuweisen' })).not.toBeInTheDocument();
});

test('with nothing to show, each block says so in an empty state', async () => {
  host.myCourses = [];
  host.matrix = matrixOf(0, 0, 0);
  host.drafts = [];
  host.inReview = [];
  answer([managerOfMarkt]);
  renderHome('developer');

  const courses = within(await screen.findByRole('region', { name: t('home.myCourses.title') }));
  expect(await courses.findByText('Ihnen ist in Apotheke am Markt keine Schulung offen.')).toBeInTheDocument();
  expect(courses.queryByRole('list')).not.toBeInTheDocument();
  const team = within(await screen.findByRole('region', { name: t('home.team.title') }));
  expect(await team.findByText('Ihrem Team ist noch keine Pflichtschulung zugewiesen.')).toBeInTheDocument();
  expect(team.getByRole('link', { name: 'Schulung zuweisen' })).toHaveAttribute('href', '/compliance/assign');
  expect(team.queryByRole('term')).not.toBeInTheDocument();
  cleanup();

  answer([]);
  renderHome('editor');
  const editorial = within(await screen.findByRole('region', { name: t('home.editorial.title') }));
  expect(await editorial.findByText('Gerade ist keine Schulung in Arbeit.')).toBeInTheDocument();
  expect(editorial.queryByRole('list')).not.toBeInTheDocument();
});

test('a block the host fails says so, and the others still show', async () => {
  fetch.mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'http://localhost');
    if (url.pathname.endsWith('/matrix')) {
      return Response.json({ status: 500 }, { status: 500 });
    }
    return answering(host)(input, init);
  });
  answer([managerOfMarkt]);
  renderHome('developer');

  const team = within(await screen.findByRole('region', { name: t('home.team.title') }));
  expect(await team.findByRole('alert')).toHaveTextContent('Der Stand des Teams konnte nicht geladen werden.');
  const courses = within(await screen.findByRole('region', { name: t('home.myCourses.title') }));
  await vi.waitFor(() => expect(courses.getAllByRole('listitem')).toHaveLength(3));
});

test('in English the role blocks speak English', async () => {
  setLanguage('en-GB', { remember: false });
  answer([managerOfMarkt]);
  renderHome('developer');

  const courses = within(await screen.findByRole('region', { name: 'My open courses' }));
  await vi.waitFor(() => expect(courses.getByText('3 open courses')).toBeInTheDocument());
  expect(courses.getByText('Was due 20/11/2026')).toBeInTheDocument();
  expect(courses.getByRole('link', { name: 'My courses' })).toHaveAttribute('href', '/learning');
  const team = await screen.findByRole('region', { name: 'Your team' });
  await vi.waitFor(() => expect(figureOf(team, 'Open mandatory courses')).toBe('3'));
  expect(figureOf(team, 'Of which overdue')).toBe('1');
  cleanup();

  answer([]);
  renderHome('editor');
  const editorial = within(await screen.findByRole('region', { name: 'In editing' }));
  expect(await editorial.findByRole('region', { name: '2 drafts' })).toBeInTheDocument();
  expect(editorial.getByRole('region', { name: 'One awaiting review or release' })).toBeInTheDocument();
});

// The start page's main element is the AI assistant (#617): the same agent panel as the assistant's page, over AG-UI at
// POST /api/agents/assistant, which a test answers with a stream it sends itself. Its runs carry the pharmacy the user
// works in as their state, as on the assistant's page; what the agent may do the host's policies decide.

const assistant = () => screen.queryByRole('region', { name: 'KI-Assistent' });

/** The host's side of a run, as POST /agents/{name} streams it: AG-UI events, one server-sent event each. */
function eventStream() {
  const encoder = new TextEncoder();
  let stream: ReadableStreamDefaultController<Uint8Array> | undefined;
  const body = new ReadableStream<Uint8Array>({
    start(controller) {
      stream = controller;
    },
  });
  return {
    response: new Response(body, { headers: { 'Content-Type': 'text/event-stream' } }),
    send: (...events: object[]) => {
      events.forEach((event) => stream?.enqueue(encoder.encode(`data: ${JSON.stringify(event)}\n\n`)));
    },
    close: () => stream?.close(),
  };
}

const started = { type: 'RUN_STARTED', threadId: 'thread-1', runId: 'run-1' };
const finished = { type: 'RUN_FINISHED', threadId: 'thread-1', runId: 'run-1' };

const isRun = (input: RequestInfo | URL) =>
  new URL(String(input), 'http://localhost').pathname === '/api/agents/assistant';

/** The host: the role blocks' requests as answering(host) answers them, and each run of the assistant as `run` streams it. */
function withAssistant(run: () => Response) {
  fetch.mockImplementation(async (input, init) => (isRun(input) ? run() : answering(host)(input, init)));
}

/** The states the runs of the assistant posted, in order. */
const runStates = () =>
  fetch.mock.calls
    .filter(([input]) => isRun(input))
    .map(([, init]) => (JSON.parse(String(init?.body)) as { state?: unknown }).state);

async function say(message: string, field = 'Nachricht', send = 'Senden') {
  const user = userEvent.setup();
  await user.type(screen.getByRole('textbox', { name: field }), message);
  await user.click(screen.getByRole('button', { name: send }));
}

test("the assistant is the start page's main element, after its heading and above the role blocks", async () => {
  answer([managerOfMarkt]);
  renderHome('developer');

  const region = await screen.findByRole('region', { name: 'KI-Assistent' });
  const team = await screen.findByRole('region', { name: t('home.team.title') });
  const slot = screen.getByRole('main').querySelector('[data-slot="assistant"]');
  expect(slot?.previousElementSibling).toBe(screen.getByRole('heading', { level: 1 }));
  expect(slot).toContainElement(region);
  expect(within(region).getByRole('heading', { level: 2, name: 'KI-Assistent' })).toBeInTheDocument();
  expect(within(region).getByRole('textbox', { name: 'Nachricht' })).toBeInTheDocument();
  expect(region.compareDocumentPosition(team) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
});

test('a message goes to the assistant with the pharmacy the user works in, which answers in text, announced', async () => {
  const run = eventStream();
  withAssistant(() => run.response);
  answer([managerOfMarkt]);
  renderHome('developer');
  await screen.findByRole('region', { name: 'KI-Assistent' });

  await say('Was ist offen?');
  run.send(started, { type: 'TEXT_MESSAGE_START', messageId: 'answer-1', role: 'assistant' });
  run.send({ type: 'TEXT_MESSAGE_CONTENT', messageId: 'answer-1', delta: '<b>Drei</b> ' });

  // While the model answers, the panel says so and takes no second message.
  const region = within(await screen.findByRole('region', { name: 'KI-Assistent' }));
  await vi.waitFor(() => expect(region.getByRole('status')).toHaveTextContent('Antwortet'));
  expect(region.getByRole('button', { name: 'Senden' })).toBeDisabled();

  run.send({ type: 'TEXT_MESSAGE_CONTENT', messageId: 'answer-1', delta: 'Schulungen.' });
  run.send({ type: 'TEXT_MESSAGE_END', messageId: 'answer-1' }, finished);
  run.close();

  // The answer is untrusted text: its markup shows as characters, never as an element.
  const messages = region.getByRole('list', { name: 'Nachrichten' });
  expect(await within(messages).findByText('<b>Drei</b> Schulungen.')).toBeInTheDocument();
  expect(messages.querySelector('b')).toBeNull();
  await vi.waitFor(() =>
    expect(region.getByRole('status')).toHaveTextContent('Antwort von assistant: <b>Drei</b> Schulungen.'),
  );
  expect(runStates()).toEqual([{ pharmacyId: managerOfMarkt.id }]);
});

test('with several pharmacies and none chosen the assistant starts once one is chosen, and acts in it', async () => {
  const user = userEvent.setup();
  withAssistant(() => eventStream().response);
  answer([markt, dom]);
  renderHome('developer');

  const choices = within(await screen.findByRole('region', { name: t('home.choosePharmacy') }));
  expect(assistant()).not.toBeInTheDocument();

  await user.click(choices.getByRole('button', { name: /Apotheke am Dom/ }));

  expect(await screen.findByRole('region', { name: 'KI-Assistent' })).toBeInTheDocument();
  await say('Was ist offen?');
  await vi.waitFor(() => expect(runStates()).toEqual([{ pharmacyId: dom.id }]));
});

test('while the memberships load the assistant does not start yet', async () => {
  renderHome('developer');
  await screen.findByRole('heading', { level: 1 });

  expect(assistant()).not.toBeInTheDocument();
  answer([dom]);
  expect(await screen.findByRole('region', { name: 'KI-Assistent' })).toBeInTheDocument();
});

// Shown to every signed-in user: nothing is hidden in the page, the host's policies decide what the agent may do.
test.each<[LocalUser, MyPharmacyDto[]]>([
  ['employee-a', [employeeOfDom]],
  ['developer', [managerOfMarkt]],
  ['editor', []],
  ['visitor', []],
])('%s has the assistant on the start page', async (user, memberships) => {
  answer(memberships);
  renderHome(user);

  const region = within(await screen.findByRole('region', { name: 'KI-Assistent' }));
  expect(region.getByRole('textbox', { name: 'Nachricht' })).toBeInTheDocument();
});

test('a user of no pharmacy talks to the assistant without one: the runs carry no pharmacy', async () => {
  withAssistant(() => eventStream().response);
  answer([]);
  renderHome('visitor');
  await screen.findByRole('region', { name: 'KI-Assistent' });

  await say('Was kann ich tun?');

  await vi.waitFor(() => expect(runStates()).toEqual([{}]));
});

// #654 review: the model chooses assign_course's pharmacy, so the confirmation names it, as on the assistant's page.
test("the confirmation of assign_course names the user's pharmacy, not its id", async () => {
  const run = eventStream();
  withAssistant(() => run.response);
  answer([managerOfMarkt]);
  renderHome('developer');
  await screen.findByRole('region', { name: 'KI-Assistent' });

  await say('Weise Hygiene zu');
  const args = { pharmacy: managerOfMarkt.id, courseTitle: 'Hygiene', learners: ['Lena Lernt'], dueDate: '2027-01-31' };
  run.send(
    started,
    { type: 'TOOL_CALL_START', toolCallId: 'call-1', toolCallName: 'assign_course', parentMessageId: 'message-1' },
    { type: 'TOOL_CALL_ARGS', toolCallId: 'call-1', delta: JSON.stringify(args) },
    { type: 'TOOL_CALL_END', toolCallId: 'call-1' },
    {
      ...finished,
      outcome: { type: 'interrupt', interrupts: [{ id: 'interrupt-1', reason: 'tool_call', toolCallId: 'call-1' }] },
    },
  );
  run.close();

  const confirmation = await screen.findByRole('region', { name: 'assign_course bestätigen' });
  const definitions = within(confirmation).getAllByRole('definition');
  expect(definitions[0]).toHaveTextContent('Apotheke am Markt');
  expect(confirmation).not.toHaveTextContent(managerOfMarkt.id);
});

// ADR 0001: without a model the host answers 503 model-not-configured; the start page says calmly that the assistant
// is unavailable, asks nothing again, and the role blocks stay.
test('without a model the start page says calmly that the assistant is unavailable, and the blocks stay', async () => {
  withAssistant(() =>
    Response.json(
      { title: 'The AI model is not configured.', status: 503, code: 'model-not-configured' },
      { status: 503, headers: { 'Content-Type': 'application/problem+json' } },
    ),
  );
  answer([managerOfMarkt]);
  renderHome('developer');
  await screen.findByRole('region', { name: 'KI-Assistent' });

  await say('Was ist offen?');

  const region = within(screen.getByRole('region', { name: 'KI-Assistent' }));
  await vi.waitFor(() => expect(region.getByRole('status')).toHaveTextContent('Der Assistent ist nicht verfügbar.'));
  expect(region.queryByRole('alert')).not.toBeInTheDocument();
  expect(region.queryByRole('textbox', { name: 'Nachricht' })).not.toBeInTheDocument();
  expect(runStates()).toHaveLength(1);
  expect(screen.getByRole('region', { name: t('home.team.title') })).toBeInTheDocument();
});

test('in English the assistant speaks English', async () => {
  setLanguage('en-GB', { remember: false });
  const run = eventStream();
  withAssistant(() => run.response);
  answer([managerOfMarkt]);
  renderHome('developer');

  const region = within(await screen.findByRole('region', { name: 'AI assistant' }));
  expect(region.getByRole('heading', { level: 2, name: 'AI assistant' })).toBeInTheDocument();
  await say('What is open?', 'Message', 'Send');
  run.send(started, { type: 'TEXT_MESSAGE_START', messageId: 'answer-1', role: 'assistant' });
  await vi.waitFor(() => expect(region.getByRole('status')).toHaveTextContent('Answering'));
});
