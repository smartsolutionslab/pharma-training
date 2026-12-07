import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { render, screen, waitFor, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest';
import type { MyPharmacyDto } from '@/api/generated';
import { setLanguage } from '@/i18n';
import { useSelectedPharmacyStore } from '@/stores/selectedPharmacy';
import AssistantPage from './AssistantPage.vue';

// D12 and D22 (#616): the assistant's pharmacy tools and assign_course act in the pharmacy the user selected, so the
// page gives its agent panel that pharmacy as the run's AG-UI state, read as each run starts; with none selected, the
// run carries no pharmacy. The panel itself is the real one, posting to a fetch the test answers.

// The page's permission probe has its own test (useCanManage.test.ts); here it refuses, so the page shows the panel only.
vi.mock('./useCanManage', () => ({ useCanManage: () => 'refused' }));

// The signed-in user's token, as src/auth/accessToken reads it for every call to the host.
vi.mock('@/auth/accessToken', () => ({ accessToken: () => 'token-of-developer' }));

const fetchMock = vi.fn<typeof fetch>();

/** The developer's memberships, as GET /organisation/pharmacies/mine answers them. */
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
  role: 'Manager',
  jobFunction: 'Pharmacist',
  canManageMembers: true,
  canAssignCourses: true,
};

/** A run as the host streams it when it has nothing to say: started and finished. */
function emptyRun() {
  const events = [
    { type: 'RUN_STARTED', threadId: 'thread-1', runId: 'run-1' },
    { type: 'RUN_FINISHED', threadId: 'thread-1', runId: 'run-1' },
  ];
  return new Response(events.map((event) => `data: ${JSON.stringify(event)}\n\n`).join(''), {
    headers: { 'Content-Type': 'text/event-stream' },
  });
}

/**
 * The host: the user's memberships at GET /organisation/pharmacies/mine, and every run of the assistant as `run` streams
 * it.
 */
function host(memberships: MyPharmacyDto[], run: () => Response): typeof fetch {
  return (input) => {
    const url = new URL(String(input), 'http://localhost');
    if (url.pathname === '/api/organisation/pharmacies/mine') {
      return Promise.resolve(
        Response.json({ items: memberships, totalCount: memberships.length, page: 1, pageSize: 100 }),
      );
    }
    return Promise.resolve(run());
  };
}

/** The states the runs of the assistant posted, in order; other requests (the memberships) are left out. */
function runStates(): unknown[] {
  return fetchMock.mock.calls
    .filter(([input]) => new URL(String(input), 'http://localhost').pathname === '/api/agents/assistant')
    .map(([, init]) => (JSON.parse(String(init?.body)) as { state?: unknown }).state);
}

async function say(message: string) {
  await userEvent.type(screen.getByRole('textbox', { name: 'Nachricht' }), message);
  await userEvent.click(screen.getByRole('button', { name: 'Senden' }));
}

beforeEach(() => {
  localStorage.clear();
  vi.stubGlobal('fetch', fetchMock);
  fetchMock.mockImplementation(() => Promise.resolve(emptyRun()));
});

afterEach(() => {
  fetchMock.mockReset();
  vi.unstubAllGlobals();
  localStorage.clear();
});

test('the panel sends the selected pharmacy as its state, and no pharmacy once none is selected', async () => {
  fetchMock.mockImplementation(host([{ ...markt, id: '019a2b3c-4d5e-7f60-8a9b-0c1d2e3f4a5b' }, dom], emptyRun));
  const pinia = createPinia();
  const selected = useSelectedPharmacyStore(pinia);
  selected.choose('019a2b3c-4d5e-7f60-8a9b-0c1d2e3f4a5b');
  render(AssistantPage, { global: { plugins: [pinia, [VueQueryPlugin, { queryClient: new QueryClient() }]] } });

  await say('Which courses are overdue?');
  await waitFor(() => expect(runStates()).toHaveLength(1));
  expect(runStates()[0]).toEqual({ pharmacyId: '019a2b3c-4d5e-7f60-8a9b-0c1d2e3f4a5b' });
  await waitFor(() => expect(screen.getByRole('button', { name: 'Senden' })).toBeEnabled());

  selected.forget();
  await say('And without a pharmacy?');
  await waitFor(() => expect(runStates()).toHaveLength(2));
  expect(runStates()[1] ?? {}).toEqual({});
});

// #661: two calls of assign_course are told apart by their course: the page names the course title as what the call
// acts on, so each confirmation's buttons carry it (the expectations below name it for the same reason).
// #654 review: the model chooses assign_course's pharmacy, so the confirmation must not show the user a bare id. The
// page describes the argument to its panel: the selected pharmacy by its name, any other value as a warning that it is
// not the selected pharmacy, with Decline only. The memberships come from GET /organisation/pharmacies/mine.
describe('the confirmation of assign_course names the pharmacy it assigns in', () => {
  /** A run that ends asking the user to confirm assign_course in the given pharmacy. */
  function askingToConfirm(pharmacy: string) {
    const args = {
      pharmacy,
      courseTitle: 'Hygiene',
      learners: ['Lena Lernt'],
      dueDate: '2027-01-31',
      recurrenceMonths: null,
    };
    const events = [
      { type: 'RUN_STARTED', threadId: 'thread-1', runId: 'run-1' },
      { type: 'TOOL_CALL_START', toolCallId: 'call-1', toolCallName: 'assign_course', parentMessageId: 'message-1' },
      { type: 'TOOL_CALL_ARGS', toolCallId: 'call-1', delta: JSON.stringify(args) },
      { type: 'TOOL_CALL_END', toolCallId: 'call-1' },
      {
        type: 'RUN_FINISHED',
        threadId: 'thread-1',
        runId: 'run-1',
        outcome: { type: 'interrupt', interrupts: [{ id: 'interrupt-1', reason: 'tool_call', toolCallId: 'call-1' }] },
      },
    ];
    return new Response(events.map((event) => `data: ${JSON.stringify(event)}\n\n`).join(''), {
      headers: { 'Content-Type': 'text/event-stream' },
    });
  }

  /**
   * Renders the page for a member of the pharmacies, with the one chosen in the store (none: nothing stored), and asks
   * the assistant, whose run asks to confirm assign_course in the pharmacy.
   */
  async function renderAsked(
    pharmacy: string,
    memberships: MyPharmacyDto[] = [markt, dom],
    chosen: string | null = markt.id,
  ) {
    setLanguage('en-GB', { remember: false });
    fetchMock.mockImplementation(host(memberships, () => askingToConfirm(pharmacy)));
    const pinia = createPinia();
    if (chosen !== null) {
      useSelectedPharmacyStore(pinia).choose(chosen);
    }
    render(AssistantPage, {
      global: { plugins: [pinia, [VueQueryPlugin, { queryClient: new QueryClient() }]] },
    });
    await userEvent.type(screen.getByRole('textbox', { name: 'Message' }), 'Assign Hygiene to Lena Lernt');
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));
    return screen.findByRole('region', { name: 'Confirm assign_course' });
  }

  /** The value the confirmation shows for its pharmacy argument. */
  function pharmacyShown(confirmation: HTMLElement) {
    const terms = within(confirmation).getAllByRole('term');
    const index = terms.findIndex((term) => term.textContent.trim() === 'pharmacy');
    return within(confirmation).getAllByRole('definition')[index]?.textContent.trim();
  }

  test('the selected pharmacy is shown by its name, and the call can be confirmed', async () => {
    const confirmation = await renderAsked(markt.id);

    await waitFor(() => expect(pharmacyShown(confirmation)).toBe('Apotheke am Markt'));
    expect(confirmation).not.toHaveTextContent(markt.id);
    expect(within(confirmation).getByRole('button', { name: 'Confirm assign_course: Hygiene' })).toBeInTheDocument();
  });

  test('another pharmacy is shown as a warning that it is not the selected one, with Decline only', async () => {
    const confirmation = await renderAsked(dom.id);

    await waitFor(() => expect(pharmacyShown(confirmation)).toMatch(/not the selected pharmacy/i));
    expect(
      within(confirmation).queryByRole('button', { name: 'Confirm assign_course: Hygiene' }),
    ).not.toBeInTheDocument();
    expect(within(confirmation).getByRole('button', { name: 'Decline assign_course: Hygiene' })).toBeInTheDocument();
  });

  // #654 review round 2: a user with one membership works in it without choosing (useCurrentPharmacy), so the store
  // holds nothing; the confirmation still names that pharmacy and offers Confirm.
  test('a user with one pharmacy, which they never chose, sees it by its name and can confirm', async () => {
    const confirmation = await renderAsked(markt.id, [markt], null);

    await waitFor(() => expect(pharmacyShown(confirmation)).toBe('Apotheke am Markt'));
    expect(within(confirmation).getByRole('button', { name: 'Confirm assign_course: Hygiene' })).toBeInTheDocument();
  });

  test('a member of several pharmacies sees the one they chose by its name and can confirm, as before', async () => {
    const confirmation = await renderAsked(dom.id, [markt, dom], dom.id);

    await waitFor(() => expect(pharmacyShown(confirmation)).toBe('Apotheke am Dom'));
    expect(within(confirmation).getByRole('button', { name: 'Confirm assign_course: Hygiene' })).toBeInTheDocument();
  });

  // #661: the third case, no pharmacy current: no membership at all, or several with none chosen. Whatever the model
  // names, the confirmation warns that it is not the selected pharmacy and offers Decline only.
  test.each([
    ['no membership', [], null],
    ['several memberships, none chosen', [markt, dom], null],
  ])('with %s, the pharmacy is shown as a warning, with Decline only', async (_, memberships, chosen) => {
    const confirmation = await renderAsked(markt.id, memberships, chosen);

    await waitFor(() => expect(pharmacyShown(confirmation)).toMatch(/not the selected pharmacy/i));
    expect(
      within(confirmation).queryByRole('button', { name: 'Confirm assign_course: Hygiene' }),
    ).not.toBeInTheDocument();
    expect(within(confirmation).getByRole('button', { name: 'Decline assign_course: Hygiene' })).toBeInTheDocument();
  });
});

// #654 review round 2: the run's state names the pharmacy the user works in, the current one of useCurrentPharmacy:
// their only membership, which nothing writes to the store, or the one they chose among several.
describe('the run carries the pharmacy the user works in', () => {
  async function renderAndSay(memberships: MyPharmacyDto[], chosen: string | null) {
    setLanguage('en-GB', { remember: false });
    fetchMock.mockImplementation(host(memberships, emptyRun));
    const pinia = createPinia();
    if (chosen !== null) {
      useSelectedPharmacyStore(pinia).choose(chosen);
    }
    render(AssistantPage, { global: { plugins: [pinia, [VueQueryPlugin, { queryClient: new QueryClient() }]] } });
    await userEvent.type(screen.getByRole('textbox', { name: 'Message' }), 'Which courses are overdue?');
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));
    await waitFor(() => expect(runStates()).toHaveLength(1));
  }

  test('a user with one pharmacy, which they never chose, sends it as the run state', async () => {
    await renderAndSay([markt], null);

    expect(runStates()[0]).toEqual({ pharmacyId: markt.id });
  });

  test('a member of several pharmacies sends the one they chose as the run state, as before', async () => {
    await renderAndSay([markt, dom], dom.id);

    expect(runStates()[0]).toEqual({ pharmacyId: dom.id });
  });

  // #661: with no pharmacy current (no membership, or several with none chosen), the run carries none.
  test.each([
    ['no membership', [], null],
    ['several memberships, none chosen', [markt, dom], null],
  ])('a user with %s sends no pharmacy as the run state', async (_, memberships, chosen) => {
    await renderAndSay(memberships, chosen);

    expect(runStates()[0]).toEqual({});
  });
});
