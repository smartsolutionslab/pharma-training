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

// The top of the page is the AI assistant's (#617): the heading, then the place kept for it, empty until it comes.
test('the top of the start page is kept free for the assistant, with nothing shown in it yet', async () => {
  answer([managerOfMarkt]);
  renderHome('developer');
  await screen.findByRole('region', { name: t('home.team.title') });

  const main = screen.getByRole('main');
  const kept = main.querySelector('[data-slot="assistant"]');
  expect(kept).not.toBeNull();
  expect(kept?.previousElementSibling).toBe(screen.getByRole('heading', { level: 1 }));
  expect(kept?.textContent).toBe('');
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
