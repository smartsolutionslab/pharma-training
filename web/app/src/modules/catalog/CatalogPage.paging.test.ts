import { cleanup, screen, waitFor, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest';
import {
  answering,
  type CatalogHost,
  catalogHost,
  coursesPath,
  type Fetch,
  manyCourses,
  never,
  readOf,
  readsOf,
  renderCatalogPage,
} from './catalogFixtures';

// The catalog's pages (#504): 20 courses a page, the page in the address (/catalog?page=2; the first page without it),
// so Reload and Back keep it; a page past the last is replaced by the last. After paging, the focus is on the list's
// heading, never on a button that has just become disabled. The page shown stays while the next one loads.

const fetch = vi.fn<Fetch>();
vi.stubGlobal('fetch', fetch);

let host: CatalogHost;

beforeEach(() => {
  localStorage.clear();
  host = catalogHost();
  host.courses = manyCourses(45);
  fetch.mockImplementation(answering(host));
});
afterEach(() => {
  fetch.mockReset();
  localStorage.clear();
});
// Without Vitest's globals, Testing Library does not unmount between tests by itself.
afterEach(cleanup);

const listHeading = () => screen.getByRole('heading', { level: 2, name: 'Veröffentlichte Schulungen' });

describe('the pager', () => {
  test('the summary describes the list, and the first page has no page in the address', async () => {
    const { router } = await renderCatalogPage();

    const summary = await screen.findByText('Einträge 1–20 von 45');
    expect(screen.getByRole('list')).toHaveAttribute('aria-describedby', summary.id);
    expect(router.currentRoute.value.query).toEqual({});
    expect(readsOf(fetch, coursesPath)).toEqual([readOf(1)]);
  });

  test('Next shows the second page in the address and from the host, and moves the focus to the list’s heading', async () => {
    const user = userEvent.setup();
    const { router } = await renderCatalogPage();

    await screen.findByText('Einträge 1–20 von 45');
    const pager = screen.getByRole('navigation', { name: 'Seiten' });
    await user.click(within(pager).getByRole('button', { name: 'Nächste Seite' }));

    await waitFor(() => expect(router.currentRoute.value.query).toEqual({ page: '2' }));
    await waitFor(() => expect(readsOf(fetch, coursesPath)).toContainEqual(readOf(2)));
    expect(await screen.findByText('Einträge 21–40 von 45')).toBeInTheDocument();
    expect(await screen.findByRole('heading', { level: 3, name: 'Schulung 21' })).toBeInTheDocument();
    expect(listHeading()).toHaveFocus();
  });

  test('Next is a push: Back returns to the first page', async () => {
    const user = userEvent.setup();
    const { router } = await renderCatalogPage();

    await screen.findByText('Einträge 1–20 von 45');
    await user.click(screen.getByRole('button', { name: 'Nächste Seite' }));
    await waitFor(() => expect(router.currentRoute.value.query).toEqual({ page: '2' }));

    router.back();
    await waitFor(() => expect(router.currentRoute.value.query).toEqual({}));
    expect(await screen.findByText('Einträge 1–20 von 45')).toBeInTheDocument();
  });

  test('Previous goes back to the first page, without a page in the address', async () => {
    const user = userEvent.setup();
    const { router } = await renderCatalogPage({ address: '/catalog?page=2' });

    await screen.findByText('Einträge 21–40 von 45');
    await user.click(screen.getByRole('button', { name: 'Vorherige Seite' }));

    await waitFor(() => expect(router.currentRoute.value.query).toEqual({}));
    expect(await screen.findByText('Einträge 1–20 von 45')).toBeInTheDocument();
    expect(listHeading()).toHaveFocus();
  });

  test('a page in the address is asked of the host when the page opens', async () => {
    await renderCatalogPage({ address: '/catalog?page=2' });

    expect(await screen.findByText('Einträge 21–40 von 45')).toBeInTheDocument();
    expect(readsOf(fetch, coursesPath)[0]).toEqual(readOf(2));
  });

  test('a page in the address that is not one is the first page', async () => {
    await renderCatalogPage({ address: '/catalog?page=abc' });

    expect(await screen.findByText('Einträge 1–20 von 45')).toBeInTheDocument();
    expect(readsOf(fetch, coursesPath)[0]).toEqual(readOf(1));
  });

  test('a page past the last one shows the last page and replaces it in the address', async () => {
    const { router } = await renderCatalogPage({ from: '/', address: '/catalog?page=9' });

    expect(await screen.findByText('Einträge 41–45 von 45')).toBeInTheDocument();
    expect(router.currentRoute.value.query).toEqual({ page: '3' });
    expect(readsOf(fetch, coursesPath)).toContainEqual(readOf(3));
    // Replaced, not pushed: Back leaves the page instead of returning to the page that does not exist.
    router.back();
    await waitFor(() => expect(router.currentRoute.value.path).toBe('/'));
  });

  test('paging keeps the rest of the address', async () => {
    const user = userEvent.setup();
    const { router } = await renderCatalogPage({ address: '/catalog?from=mail' });

    await screen.findByText('Einträge 1–20 von 45');
    await user.click(screen.getByRole('button', { name: 'Nächste Seite' }));

    await waitFor(() => expect(router.currentRoute.value.query).toEqual({ from: 'mail', page: '2' }));
  });

  test('a page past the last one is replaced and keeps the rest of the address', async () => {
    const { router } = await renderCatalogPage({ address: '/catalog?from=mail&page=9' });

    await screen.findByText('Einträge 41–45 von 45');
    expect(router.currentRoute.value.query).toEqual({ from: 'mail', page: '3' });
  });

  test('a page size in the address changes nothing', async () => {
    await renderCatalogPage({ address: '/catalog?pageSize=50' });

    await screen.findByText('Einträge 1–20 von 45');
    expect(readsOf(fetch, coursesPath)).toEqual([readOf(1)]);
  });

  test('while the next page loads, the cards shown stay and the list is busy', async () => {
    const user = userEvent.setup();
    await renderCatalogPage();

    await screen.findByText('Einträge 1–20 von 45');
    host.catalog = never;
    await user.click(screen.getByRole('button', { name: 'Nächste Seite' }));

    await waitFor(() => expect(screen.getByRole('list')).toHaveAttribute('aria-busy', 'true'));
    expect(screen.getByRole('heading', { level: 3, name: 'Schulung 01' })).toBeInTheDocument();
  });
});
