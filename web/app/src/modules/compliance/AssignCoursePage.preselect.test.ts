import { cleanup, screen, waitFor, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest';
import type { CatalogCourseDto, CatalogCourseVersionDto, CatalogCourseVersionStatus } from '@/api/generated';
import { t } from '@/i18n';
import { useSelectedPharmacyStore } from '@/stores/selectedPharmacy';
import {
  anna,
  catalogPath,
  chooseButton,
  dom,
  type Fetch,
  hostFrom,
  hostState,
  type HostState,
  hygiene,
  labelling,
  markt,
  memberCheckbox,
  nextButton,
  now,
  postsOf,
  readsOf,
  renderAssignPage,
  setDueDate,
  stepHeading,
  submitButton,
} from './assignCourseFixtures';

// A course chosen through the address (#504): the catalog's card links to /compliance/assign?courseVersionId=<id>. The
// page reads that version from the catalog (GET /catalog/course-versions/{id}) and, if it is the course's current
// version and not retired, chooses its course; the wizard stays on the course step with it chosen, and the address
// loses the parameter. Anything else (a version superseded or retired, one that does not exist, a failure, an id that
// is not one) chooses nothing and says nothing. Catalog's status is for display; the host decides when assigning.

const notify = vi.hoisted(() => ({ success: vi.fn(), failure: vi.fn() }));
vi.mock('@/lib/notify', () => ({ notify }));

const host = vi.fn<Fetch>();
vi.stubGlobal('fetch', host);

let state: HostState;
/** The catalog's answer to GET /catalog/course-versions/{id}, by id; 404 for any other. */
let versions: Record<string, () => Promise<Response>>;

const versionPath = (id: string) => `/api/catalog/course-versions/${id}`;

/** A course's version as the catalog answers it, current and not retired unless a test says otherwise. */
function versionOf(
  course: CatalogCourseDto,
  status: CatalogCourseVersionStatus = 'Current',
  isRetired = false,
): CatalogCourseVersionDto {
  return {
    courseId: course.courseId,
    courseVersionId: course.courseVersionId,
    versionNumber: course.versionNumber,
    title: course.title,
    validityMonths: course.validityMonths,
    isRetired,
    status,
    chapters: [],
    description: course.description,
    thumbnailUrl: course.thumbnailUrl,
  };
}

/** The host of the other tests, which also answers the course versions in `versions`. */
function hostWithVersions(): Fetch {
  const rest = hostFrom(state);
  return async (input, init) => {
    const url = new URL(String(input), 'http://localhost');
    const version = /^\/api\/catalog\/course-versions\/([^/]+)$/.exec(url.pathname)?.[1];
    if ((init?.method ?? 'GET') === 'GET' && version !== undefined) {
      return (versions[version] ?? (async () => new Response('', { status: 404 })))();
    }
    return rest(input, init);
  };
}

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(now);
  localStorage.clear();
  state = hostState();
  versions = { [hygiene.courseVersionId]: async () => Response.json(versionOf(hygiene)) };
  host.mockImplementation(hostWithVersions());
});
afterEach(() => {
  vi.useRealTimers();
  host.mockReset();
  localStorage.clear();
});
// Without Vitest's globals, Testing Library does not unmount between tests by itself.
afterEach(cleanup);

const addressOf = (courseVersionId: string) => `/compliance/assign?courseVersionId=${courseVersionId}`;
const chosenLine = (course: CatalogCourseDto) => `Gewählt: ${course.title}`;

/** The status line naming the chosen course, once it shows. */
async function chosenStatus(course: CatalogCourseDto): Promise<HTMLElement> {
  const line = await screen.findByText(chosenLine(course));
  const status = line.closest<HTMLElement>('[role="status"]');
  expect(status, `${chosenLine(course)} is a status`).not.toBeNull();
  return status ?? line;
}

test('the course of a current version in the address is chosen, and Next goes on to the learners', async () => {
  const user = userEvent.setup();
  await renderAssignPage({ address: addressOf(hygiene.courseVersionId) });

  expect(await chosenStatus(hygiene)).toBeInTheDocument();
  expect(readsOf(host, versionPath(hygiene.courseVersionId))).toHaveLength(1);
  expect(screen.getByRole('heading', { level: 2, name: t('compliance.assign.course.title') })).toBeInTheDocument();
  expect(await chooseButton(hygiene)).toHaveAttribute('aria-pressed', 'true');
  expect(await chooseButton(labelling)).toHaveAttribute('aria-pressed', 'false');

  await user.click(nextButton());

  expect(await stepHeading('compliance.assign.learners.title')).toBeInTheDocument();
  expect(screen.queryByText(t('compliance.assign.course.required'))).not.toBeInTheDocument();
});

test('a course chosen through the address that is not on the page shown is still named', async () => {
  const other: CatalogCourseDto = {
    ...labelling,
    courseId: '0198c1a0-0000-7000-8000-0000000000c9',
    courseVersionId: '0198c1a0-0000-7000-8000-0000000000d9',
    title: 'Auf Seite zwei',
  };
  versions[other.courseVersionId] = async () => Response.json(versionOf(other));
  await renderAssignPage({ address: addressOf(other.courseVersionId) });

  expect(await chosenStatus(other)).toBeInTheDocument();
  await chooseButton(hygiene);
  expect(screen.queryByRole('heading', { level: 3, name: other.title })).not.toBeInTheDocument();
});

// The page starts the wizard afresh when the current pharmacy changes, which it also does when the pharmacy first
// becomes known: the preselection must outlast that.
test('the preselection survives the current pharmacy becoming known after the page opened', async () => {
  let answerMemberships: () => void = () => undefined;
  const memberships = new Promise<void>((resolve) => {
    answerMemberships = resolve;
  });
  const rest = hostWithVersions();
  host.mockImplementation(async (input, init) => {
    if (new URL(String(input), 'http://localhost').pathname === '/api/organisation/pharmacies/mine') {
      await memberships;
    }
    return rest(input, init);
  });
  await renderAssignPage({ address: addressOf(hygiene.courseVersionId) });

  await waitFor(() => expect(readsOf(host, '/api/organisation/pharmacies/mine')).toHaveLength(1));
  answerMemberships();

  expect(await chosenStatus(hygiene)).toBeInTheDocument();
  expect(await chooseButton(hygiene)).toHaveAttribute('aria-pressed', 'true');
});

test('once applied, the parameter leaves the address, replaced, so Back never applies it again', async () => {
  const { router } = await renderAssignPage({ from: '/', address: addressOf(hygiene.courseVersionId) });

  await chosenStatus(hygiene);
  await waitFor(() => expect(router.currentRoute.value.query).toEqual({}));
  expect(router.currentRoute.value.path).toBe('/compliance/assign');

  router.back();
  await waitFor(() => expect(router.currentRoute.value.path).toBe('/'));
});

describe('nothing is chosen, and nothing is said, for', () => {
  test.each([
    ['a superseded version', () => Response.json(versionOf(hygiene, 'Superseded'))],
    ['a retired version', () => Response.json(versionOf(hygiene, 'Retired', true))],
    ['a version marked retired', () => Response.json(versionOf(hygiene, 'Current', true))],
    ['a version that does not exist', () => new Response('', { status: 404 })],
    ['a failure', () => new Response('', { status: 500 })],
  ])('%s', async (_case, answer) => {
    const user = userEvent.setup();
    versions[hygiene.courseVersionId] = async () => answer();
    await renderAssignPage({ address: addressOf(hygiene.courseVersionId) });

    await waitFor(() => expect(readsOf(host, versionPath(hygiene.courseVersionId))).toHaveLength(1));
    expect(await chooseButton(hygiene)).toHaveAttribute('aria-pressed', 'false');
    expect(screen.queryByText(chosenLine(hygiene))).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();

    // As without the parameter: Next asks for a course.
    await user.click(nextButton());
    expect(await screen.findByRole('alert')).toHaveTextContent(t('compliance.assign.course.required'));
  });
});

test('an id that is not one is not asked of the host, and nothing is chosen', async () => {
  await renderAssignPage({ address: '/compliance/assign?courseVersionId=abc' });

  expect(await chooseButton(hygiene)).toHaveAttribute('aria-pressed', 'false');
  const versionReads = host.mock.calls
    .map(([input]) => new URL(String(input), 'http://localhost').pathname)
    .filter((path) => path.startsWith('/api/catalog/course-versions/'));
  expect(versionReads).toEqual([]);
  expect(screen.queryByText(/^Gewählt: /)).not.toBeInTheDocument();
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
});

test('switching the pharmacy after the preselection starts the wizard afresh, nothing chosen', async () => {
  state.memberships = [markt, dom];
  localStorage.setItem('pharmacy', markt.id);
  const { pinia } = await renderAssignPage({ address: addressOf(hygiene.courseVersionId) });
  await chosenStatus(hygiene);

  useSelectedPharmacyStore(pinia).choose(dom.id);

  await waitFor(() => expect(screen.queryByText(chosenLine(hygiene))).not.toBeInTheDocument());
  expect(await chooseButton(hygiene)).toHaveAttribute('aria-pressed', 'false');
});

test('the assignment sent carries the course chosen through the address', async () => {
  const user = userEvent.setup();
  await renderAssignPage({ address: addressOf(hygiene.courseVersionId) });
  await chosenStatus(hygiene);

  await user.click(nextButton());
  await stepHeading('compliance.assign.learners.title');
  await user.click(await memberCheckbox(anna));
  await user.click(nextButton());
  await stepHeading('compliance.assign.due.title');
  await setDueDate('2027-03-15');
  await user.click(nextButton());
  await stepHeading('compliance.assign.review.title');
  await user.click(submitButton());

  await stepHeading('compliance.assign.result.title');
  expect(postsOf(host)).toEqual([
    {
      url: `/api/compliance/pharmacies/${markt.id}/assignments`,
      body: { courseId: hygiene.courseId, personIds: [anna.personId], dueDate: '2027-03-15', recurrenceMonths: null },
    },
  ]);
});

// #504's review: the version's answer may come late. What the user did meanwhile wins: a course chosen by hand stays
// chosen, and a pharmacy switch drops the preselection (spec 1.6), whenever the answer arrives.
describe('an answer that comes late', () => {
  /** The version's answer, held back until the test releases it. */
  function heldBack() {
    let release: () => void = () => undefined;
    const released = new Promise<void>((resolve) => {
      release = resolve;
    });
    versions[hygiene.courseVersionId] = async () => {
      await released;
      return Response.json(versionOf(hygiene));
    };
    return () => release();
  }

  test('does not replace a course the user chose meanwhile: the review names the course chosen by hand', async () => {
    const user = userEvent.setup();
    const release = heldBack();
    const { queryClient } = await renderAssignPage({ address: addressOf(hygiene.courseVersionId) });
    await waitFor(() => expect(readsOf(host, versionPath(hygiene.courseVersionId))).toHaveLength(1));

    await user.click(await chooseButton(labelling));
    await user.click(nextButton());
    await stepHeading('compliance.assign.learners.title');
    release();
    await waitFor(() => expect(queryClient.isFetching()).toBe(0));

    await user.click(await memberCheckbox(anna));
    await user.click(nextButton());
    await stepHeading('compliance.assign.due.title');
    await setDueDate('2027-03-15');
    await user.click(nextButton());
    const review = await stepHeading('compliance.assign.review.title');
    const section = review.closest('section') ?? document.body;
    expect(within(section).getAllByRole('definition')[0]).toHaveTextContent(labelling.title);
    expect(section).not.toHaveTextContent(hygiene.title);
  });

  test('chooses nothing once the pharmacy was switched before it came', async () => {
    const release = heldBack();
    state.memberships = [markt, dom];
    localStorage.setItem('pharmacy', markt.id);
    const { pinia, queryClient } = await renderAssignPage({ address: addressOf(hygiene.courseVersionId) });
    await chooseButton(hygiene);
    await waitFor(() => expect(readsOf(host, versionPath(hygiene.courseVersionId))).toHaveLength(1));

    useSelectedPharmacyStore(pinia).choose(dom.id);
    await waitFor(() => expect(readsOf(host, catalogPath).length).toBeGreaterThan(0));
    release();
    await waitFor(() => expect(queryClient.isFetching()).toBe(0));

    expect(await chooseButton(hygiene)).toHaveAttribute('aria-pressed', 'false');
    expect(screen.queryByText(chosenLine(hygiene))).not.toBeInTheDocument();
  });
});

// A status that is in the page from the start is announced when its text changes; one that appears with its text may
// not be. The course step keeps its status, empty until a course is chosen.
test('the course step’s status is there before a course is chosen, and then names it', async () => {
  const user = userEvent.setup();
  await renderAssignPage();
  await chooseButton(hygiene);

  const region = screen.getByRole('region', { name: t('compliance.assign.course.title') });
  const statuses = within(region).queryAllByRole('status');
  expect(statuses, 'one status on the course step, empty').toHaveLength(1);
  const status = statuses[0] ?? region;
  expect(status).toHaveTextContent(/^$/);

  await user.click(await chooseButton(hygiene));

  await waitFor(() => expect(status).toHaveTextContent(chosenLine(hygiene)));
  expect(status).toBeInTheDocument();
});
