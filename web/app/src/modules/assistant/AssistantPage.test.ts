import { render, screen, waitFor } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { createPinia } from 'pinia';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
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

/** The state the n-th run posted. */
function postedState(call: number): unknown {
  const init = fetchMock.mock.calls[call]?.[1];
  return (JSON.parse(String(init?.body)) as { state?: unknown }).state;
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
  const pinia = createPinia();
  const selected = useSelectedPharmacyStore(pinia);
  selected.choose('019a2b3c-4d5e-7f60-8a9b-0c1d2e3f4a5b');
  render(AssistantPage, { global: { plugins: [pinia] } });

  await say('Which courses are overdue?');
  await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(1));
  expect(postedState(0)).toEqual({ pharmacyId: '019a2b3c-4d5e-7f60-8a9b-0c1d2e3f4a5b' });
  await waitFor(() => expect(screen.getByRole('button', { name: 'Senden' })).toBeEnabled());

  selected.forget();
  await say('And without a pharmacy?');
  await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2));
  expect(postedState(1) ?? {}).toEqual({});
});
