import { cleanup, screen, waitFor } from '@testing-library/vue';
import { createPinia } from 'pinia';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import type { MyPharmacyDto } from '@/api/generated';
import { useSelectedPharmacyStore } from '@/stores/selectedPharmacy';
import {
  type Fetch,
  answering,
  markt,
  matrixHost,
  type MatrixHost,
  matrixPath,
  never,
  now,
  pagedTeam,
  readsOf,
  renderMatrixPage,
  teamMatrix,
} from './matrixFixtures';

// The team matrix across pharmacies (#686): the matrix shown is kept while another page or job function of the same
// pharmacy loads, but never another pharmacy's, whose members and their assignments are not the one chosen.

const fetch = vi.fn<Fetch>();
vi.stubGlobal('fetch', fetch);

/** A second pharmacy the same manager works in. */
const ufer: MyPharmacyDto = {
  ...markt,
  id: '0198c1a0-0000-7000-8000-0000000000a2',
  name: 'Apotheke am Ufer',
  membershipId: '0198c1a0-0000-7000-8000-0000000000b2',
};

let host: MatrixHost;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(now);
  localStorage.clear();
  host = matrixHost();
  host.memberships = [markt, ufer];
  host.matrix = (pharmacyId) => (pharmacyId === ufer.id ? never() : Promise.resolve(Response.json(teamMatrix())));
  fetch.mockImplementation(answering(host));
});
afterEach(() => {
  vi.useRealTimers();
  fetch.mockReset();
  localStorage.clear();
});
// Without Vitest's globals, Testing Library does not unmount between tests by itself.
afterEach(cleanup);

test('choosing another pharmacy does not show the first one’s team while its own matrix loads', async () => {
  const pinia = createPinia();
  const store = useSelectedPharmacyStore(pinia);
  store.choose(markt.id);
  await renderMatrixPage({ pinia });
  expect(await screen.findByRole('rowheader', { name: /^Anna Albers/ })).toBeInTheDocument();

  store.choose(ufer.id);

  await waitFor(() => expect(readsOf(fetch, matrixPath(ufer))).not.toHaveLength(0));
  await waitFor(() => expect(screen.queryByRole('rowheader', { name: /^Anna Albers/ })).not.toBeInTheDocument());
  expect(screen.queryByRole('rowheader', { name: /^Berta Braun/ })).not.toBeInTheDocument();
});

test('another page of the same pharmacy keeps the team shown while it loads', async () => {
  host.memberships = [markt];
  const pages = pagedTeam(60);
  host.matrix = (pharmacyId, url) => (url.searchParams.get('page') === '2' ? never() : pages(pharmacyId, url));
  const { router } = await renderMatrixPage();
  expect(await screen.findByRole('rowheader', { name: /^Mitglied 01/ })).toBeInTheDocument();

  await router.push('/compliance?page=2');

  await waitFor(() => expect(readsOf(fetch, matrixPath())).toContainEqual(expect.objectContaining({ page: '2' })));
  expect(screen.getByRole('rowheader', { name: /^Mitglied 01/ })).toBeInTheDocument();
});

// From #760's review: TanStack Query keeps placeholder data it already shows when the placeholder function is the same,
// without asking it again. So a switch while another page of the first pharmacy was still loading kept that pharmacy's
// team under the second one.
test('choosing another pharmacy while another page of the first one loads does not keep the first one’s team', async () => {
  const pages = pagedTeam(60);
  host.matrix = (pharmacyId, url) =>
    pharmacyId === ufer.id || url.searchParams.get('page') === '2' ? never() : pages(pharmacyId, url);
  const pinia = createPinia();
  const store = useSelectedPharmacyStore(pinia);
  store.choose(markt.id);
  const { router } = await renderMatrixPage({ pinia });
  expect(await screen.findByRole('rowheader', { name: /^Mitglied 01/ })).toBeInTheDocument();

  await router.push('/compliance?page=2');
  await waitFor(() => expect(readsOf(fetch, matrixPath())).toContainEqual(expect.objectContaining({ page: '2' })));
  expect(screen.getByRole('rowheader', { name: /^Mitglied 01/ })).toBeInTheDocument();

  store.choose(ufer.id);

  await waitFor(() => expect(readsOf(fetch, matrixPath(ufer))).not.toHaveLength(0));
  await waitFor(() => expect(screen.queryByRole('rowheader', { name: /^Mitglied 01/ })).not.toBeInTheDocument());
});
