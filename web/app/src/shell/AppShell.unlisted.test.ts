import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { render, screen, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import type { User } from 'oidc-client-ts';
import { createPinia } from 'pinia';
import { beforeEach, expect, test, vi } from 'vitest';
import { computed, type Plugin } from 'vue';
import { createMemoryHistory } from 'vue-router';
import type { MyPharmacyDto, PagedResultOfMyPharmacyDto } from '@/api/generated';
import App from '@/App.vue';
import { type Auth, authKey } from '@/auth/useAuth';
import { createAppRouter } from '@/router';
import { setLanguage, t } from '@/i18n';

// The start page's blocks (#614) ask the host through the query client; their answers never come here.
vi.stubGlobal('fetch', () => new Promise<Response>(() => undefined));

// Assessment is routable without a navigation entry (#506): its tests are reached from the course player, never from
// the sidebar, the palette or a crumb of its own, and its own address, which has no page, leads to the courses.

// The user menu has its own test; here it stands in, so this test checks the shell around it.
vi.mock('@/auth/UserMenu.vue', async () => {
  const { h } = await import('vue');
  return { default: { render: () => h('p', 'The user menu') } };
});

// Each module's page, each page below it, each detail and each entry stands in as its title in the language shown: a
// real module's page needs the host, which this test does not have. The route is spread, so what it declares beyond
// its page (whether it is listed, where its address leads) is the module's own.
vi.mock('@/modules', async (importOriginal) => {
  const { h } = await import('vue');
  const { t } = await import('@/i18n');
  const modules = await importOriginal<typeof import('@/modules')>();
  const page = (titleKey: string) => ({ render: () => h('main', [h('h1', t(titleKey))]) });
  return {
    ...modules,
    moduleRoutes: modules.moduleRoutes.map((route) => ({
      ...route,
      component: page(route.titleKey),
      pages: route.pages?.map((below) => ({ ...below, component: page(below.titleKey) })),
      details: route.details?.map((detail) => ({ ...detail, component: page(detail.titleKey) })),
      entries: route.entries?.map((entry) => ({ ...entry, component: page(entry.titleKey) })),
    })),
  };
});

// GET /organisation/pharmacies/mine as useMyPharmacies answers it: TanStack Query's refs, which a test sets.
const pharmacies = await vi.hoisted(async () => {
  const { ref } = await import('vue');
  return {
    data: ref<PagedResultOfMyPharmacyDto | undefined>(undefined),
    isPending: ref(false),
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

const sessionId = '0198c1a0-0000-7000-8000-0000000000c1';

beforeEach(() => {
  localStorage.clear();
});

/** A signed-in user whose ID token holds these realm roles. */
function signedInWith(roles: string[]): Plugin {
  const auth = {
    user: computed(() => ({ profile: { preferred_username: 'someone', realm_access: { roles } } }) as unknown as User),
    isAuthenticated: computed(() => true),
  } as unknown as Auth;
  return { install: (app) => app.provide(authKey, auth) };
}

/** The shell at an address, for a user with these memberships and realm roles. */
async function renderAt(
  path: string,
  { roles = [], memberships = [dom] }: { roles?: string[]; memberships?: MyPharmacyDto[] } = {},
) {
  pharmacies.data.value = { items: memberships, totalCount: memberships.length, page: 1, pageSize: 100 };
  pharmacies.isPending.value = false;
  pharmacies.isError.value = false;
  const router = createAppRouter(createMemoryHistory());
  await router.push(path);
  render(App, {
    global: {
      plugins: [router, createPinia(), [VueQueryPlugin, { queryClient: new QueryClient() }], signedInWith(roles)],
    },
  });
  return router;
}

const sidebar = () => within(screen.getByRole('navigation', { name: t('shell.navigation.label') }));
const breadcrumbItems = () =>
  within(screen.getByRole('navigation', { name: t('ui.breadcrumb.label') }))
    .getAllByRole('listitem')
    .map((item) => item.textContent.trim())
    .filter((text) => text !== '');

const audiences = [
  { who: 'an employee', memberships: [dom], roles: [] },
  { who: 'a member who may manage the pharmacy', memberships: [markt], roles: [] },
  { who: 'an editor who is an employee', memberships: [dom], roles: ['editor'] },
  { who: 'an editor of no pharmacy', memberships: [], roles: ['editor'] },
  { who: 'a user of no pharmacy and no role', memberships: [], roles: [] },
];

test.each(audiences)('the sidebar lists no tests for $who', async ({ memberships, roles }) => {
  await renderAt('/', { memberships, roles });

  expect(sidebar().queryByRole('link', { name: t('modules.assessment.title') })).not.toBeInTheDocument();
  expect(
    sidebar()
      .getAllByRole('link')
      .filter((link) => (link.getAttribute('href') ?? '').startsWith('/assessment')),
  ).toEqual([]);
});

test.each(audiences)('the command palette offers $who no tests', async ({ memberships, roles }) => {
  const user = userEvent.setup();
  await renderAt('/', { memberships, roles });

  await user.keyboard('{Control>}k{/Control}');
  const dialog = await screen.findByRole('dialog', { name: t('shell.palette.title') });

  expect(within(dialog).getByRole('option', { name: t('shell.home') })).toBeInTheDocument();
  expect(within(dialog).queryByRole('option', { name: t('modules.assessment.title') })).not.toBeInTheDocument();
});

test('at /assessment a member lands on their courses', async () => {
  const router = await renderAt('/assessment');

  expect(router.currentRoute.value.path).toBe('/learning');
  expect(await screen.findByRole('heading', { level: 1, name: t('modules.learning.title') })).toBeInTheDocument();
  expect(sidebar().getByRole('link', { name: t('modules.learning.title') })).toHaveAttribute('aria-current', 'page');
  expect(screen.queryByRole('heading', { name: t('modules.assessment.title') })).not.toBeInTheDocument();
});

test('at /assessment a user of no pharmacy is led to the courses and told they are not available', async () => {
  const router = await renderAt('/assessment', { memberships: [] });

  expect(router.currentRoute.value.path).toBe('/learning');
  expect(await screen.findByRole('heading', { name: t('shell.gate.notAvailable') })).toBeInTheDocument();
});

test('a member opens a test from the course, though Tests is in no navigation', async () => {
  await renderAt(`/assessment/sessions/${sessionId}`);

  expect(
    await screen.findByRole('heading', { level: 1, name: t('modules.assessment.details.test.title') }),
  ).toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: t('shell.gate.notAvailable') })).not.toBeInTheDocument();
  expect(sidebar().queryByRole('link', { name: t('modules.assessment.title') })).not.toBeInTheDocument();
});

test("a member opens a test's result, though Tests is in no navigation", async () => {
  await renderAt(`/assessment/sessions/${sessionId}/result`);

  expect(
    await screen.findByRole('heading', { level: 1, name: t('modules.assessment.details.result.title') }),
  ).toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: t('shell.gate.notAvailable') })).not.toBeInTheDocument();
  expect(sidebar().queryByRole('link', { name: t('modules.assessment.title') })).not.toBeInTheDocument();
});

test('at a test the breadcrumbs lead home and name the test, without a crumb for Tests', async () => {
  await renderAt(`/assessment/sessions/${sessionId}`);
  await screen.findByRole('heading', { level: 1, name: t('modules.assessment.details.test.title') });

  const breadcrumbs = within(screen.getByRole('navigation', { name: t('ui.breadcrumb.label') }));
  expect(breadcrumbItems()).toEqual([t('shell.home'), t('modules.assessment.details.test.title')]);
  expect(breadcrumbs.getByRole('link', { name: t('shell.home') })).toHaveAttribute('href', '/');
  expect(breadcrumbs.queryAllByRole('link').filter((link) => link.getAttribute('href') === '/assessment')).toEqual([]);
  expect(breadcrumbs.getByText(t('modules.assessment.details.test.title'))).toHaveAttribute('aria-current', 'page');
});

test("at a test's result the breadcrumbs lead home and name the result", async () => {
  await renderAt(`/assessment/sessions/${sessionId}/result`);
  await screen.findByRole('heading', { level: 1, name: t('modules.assessment.details.result.title') });

  expect(breadcrumbItems()).toEqual([t('shell.home'), t('modules.assessment.details.result.title')]);
});

test('switched to English, the breadcrumbs at a test name it in English, without Tests', async () => {
  setLanguage('en-GB', { remember: false });
  await renderAt(`/assessment/sessions/${sessionId}`);
  await screen.findByRole('heading', { level: 1, name: 'Test' });

  expect(breadcrumbItems()).toEqual(['Home', 'Test']);
});
