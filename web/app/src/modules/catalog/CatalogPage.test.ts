import { cleanup, screen, waitFor, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest';
import { setLanguage, t } from '@/i18n';
import {
  answering,
  type CatalogHost,
  catalogHost,
  coursesPath,
  type Fetch,
  hygiene,
  labelling,
  membersOnly,
  narcotics,
  never,
  published,
  readOf,
  readsOf,
  renderCatalogPage,
} from './catalogFixtures';

// The catalog page (#504) is the real catalog now, not the module's sample: the published courses as cards, each with
// its picture (or the placeholder), its title, its description, its version and how long a certificate is valid, and,
// for a manager whose current pharmacy may assign courses, a link to assign it. The paging has a file of its own.

const fetch = vi.fn<Fetch>();
vi.stubGlobal('fetch', fetch);

let host: CatalogHost;

beforeEach(() => {
  localStorage.clear();
  host = catalogHost();
  fetch.mockImplementation(answering(host));
});
afterEach(() => {
  fetch.mockReset();
  localStorage.clear();
});
// Without Vitest's globals, Testing Library does not unmount between tests by itself.
afterEach(cleanup);

const listRegion = () => screen.findByRole('region', { name: 'Veröffentlichte Schulungen' });

/** A course's list item, found by its title, the card's h3. */
async function itemOf(title: string): Promise<HTMLElement> {
  const list = within(await listRegion()).getByRole('list');
  const heading = await within(list).findByRole('heading', { level: 3, name: title });
  const item = heading.closest<HTMLElement>('li');
  expect(item, `${title} is in a list item`).not.toBeNull();
  return item ?? heading;
}

const assignLink = (title: string) => `Zuweisen: ${title}`;

test('the page is headed Schulungskatalog and lists the published courses in a region of their own', async () => {
  await renderCatalogPage();

  const heading = screen.getByRole('heading', { level: 1, name: 'Schulungskatalog' });
  expect(heading).toHaveClass('text-title');
  const region = await listRegion();
  const listHeading = within(region).getByRole('heading', { level: 2, name: 'Veröffentlichte Schulungen' });
  expect(listHeading).toHaveAttribute('tabindex', '-1');
  const list = within(region).getByRole('list');
  expect(
    within(list)
      .getAllByRole('listitem')
      .map((item) => within(item).getByRole('heading', { level: 3 }).textContent?.trim()),
  ).toEqual(published.map((course) => course.title));
});

test('each card shows its description, its version and how long it is valid', async () => {
  await renderCatalogPage();

  const item = await itemOf(hygiene.title);
  expect(within(item).getByText(hygiene.description ?? '')).toHaveClass('line-clamp-3');
  expect(item).toHaveTextContent('Version 2');
  expect(item).toHaveTextContent('12 Monate');
  const other = await itemOf(labelling.title);
  expect(other).toHaveTextContent(labelling.description ?? '');
  expect(other).toHaveTextContent('Version 1');
  expect(other).toHaveTextContent('24 Monate');
});

test('a course stored without a description shows no words in its place', async () => {
  await renderCatalogPage();

  const item = await itemOf(narcotics.title);
  expect(item.querySelectorAll('p.line-clamp-3')).toHaveLength(0);
  expect(item).toHaveTextContent('Version 3');
});

test('a course with a picture shows it, decorative and lazy; one without shows the placeholder', async () => {
  await renderCatalogPage();

  const pictured = await itemOf(hygiene.title);
  const image = pictured.querySelector('img');
  expect(image).toHaveAttribute('src', hygiene.thumbnailUrl ?? '');
  expect(image).toHaveAttribute('alt', '');
  expect(image).toHaveAttribute('loading', 'lazy');
  expect(within(pictured).queryAllByRole('img')).toEqual([]);
  for (const course of [labelling, narcotics]) {
    const plain = await itemOf(course.title);
    expect(plain.querySelector('img')).toBeNull();
    expect(plain.querySelector('[data-slot="course-thumbnail-placeholder"]')).not.toBeNull();
  }
});

describe('assigning', () => {
  test('a manager who may assign courses has a link on each card to assign it, with the course chosen', async () => {
    await renderCatalogPage();

    for (const course of published) {
      const item = await itemOf(course.title);
      const link = within(item).getByRole('link', { name: assignLink(course.title) });
      expect(link).toHaveTextContent(/^Zuweisen$/);
      expect(link).toHaveAttribute('href', `/compliance/assign?courseVersionId=${course.courseVersionId}`);
    }
  });

  test('a manager who may not assign courses in the current pharmacy has no such link', async () => {
    host.memberships = [membersOnly];
    await renderCatalogPage();

    await itemOf(hygiene.title);
    expect(screen.queryAllByRole('link', { name: /^Zuweisen: / })).toEqual([]);
  });
});

test('the catalog is read a page of 20 at a time, from the first', async () => {
  await renderCatalogPage();

  await itemOf(hygiene.title);
  expect(readsOf(fetch, coursesPath)).toEqual([readOf(1)]);
});

test('while the catalog loads it says so to screen readers and shows skeleton cards, not a list', async () => {
  host.catalog = never;
  await renderCatalogPage();

  const main = screen.getByRole('main');
  await waitFor(() => expect(within(main).getByRole('status')).toHaveTextContent('Wird geladen…'));
  expect(within(main).getByRole('status')).toHaveClass('sr-only');
  const skeletonCards = Array.from(main.querySelectorAll<HTMLElement>('[aria-hidden="true"]')).filter(
    (element) =>
      element.querySelector('[data-slot="skeleton"]') !== null &&
      element.parentElement?.closest('[aria-hidden="true"]') === null,
  );
  expect(skeletonCards).toHaveLength(4);
  expect(screen.queryByRole('list')).not.toBeInTheDocument();
});

test('an empty catalog says no course is published yet, and offers nothing to do', async () => {
  host.courses = [];
  await renderCatalogPage();

  const said = await screen.findByText('Es ist noch keine Schulung veröffentlicht.');
  const empty = said.closest<HTMLElement>('[data-slot="empty-state"]');
  expect(empty).not.toBeNull();
  expect(within(empty ?? said).queryByRole('link')).not.toBeInTheDocument();
  expect(within(empty ?? said).queryByRole('button')).not.toBeInTheDocument();
  expect(screen.queryByRole('list')).not.toBeInTheDocument();
});

describe('a failure', () => {
  test('says so in an alert in the list’s place, and Retry reads the catalog again and shows it', async () => {
    const user = userEvent.setup();
    host.catalog = async () => new Response('', { status: 500 });
    await renderCatalogPage();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(/\S/);
    expect(screen.queryByRole('list')).not.toBeInTheDocument();
    host.catalog = undefined;
    await user.click(within(alert).getByRole('button'));

    expect(await itemOf(hygiene.title)).toBeInTheDocument();
    expect(readsOf(fetch, coursesPath)).toHaveLength(2);
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  test('of a read in the background keeps the cards shown', async () => {
    const { queryClient } = await renderCatalogPage();
    await itemOf(hygiene.title);

    host.catalog = async () => new Response('', { status: 500 });
    await queryClient.invalidateQueries();

    await waitFor(() => expect(readsOf(fetch, coursesPath)).toHaveLength(2));
    await waitFor(() => expect(queryClient.isFetching()).toBe(0));
    expect(await itemOf(hygiene.title)).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });
});

test('in English, the page speaks English', async () => {
  setLanguage('en-GB', { remember: false });
  await renderCatalogPage();

  expect(screen.getByRole('heading', { level: 1, name: t('modules.catalog.title') })).toBeInTheDocument();
  expect(t('catalog.courses.title')).not.toBe('Veröffentlichte Schulungen');
  expect(await screen.findByRole('region', { name: t('catalog.courses.title') })).toBeInTheDocument();
  const item = (await screen.findByRole('heading', { level: 3, name: hygiene.title })).closest('li');
  expect(item).toHaveTextContent('Valid for 12 months');
  expect(item).not.toHaveTextContent('Monate');
  expect(
    screen.getByRole('link', { name: t('catalog.courses.assignCourse', { title: hygiene.title }) }),
  ).toHaveAttribute('href', `/compliance/assign?courseVersionId=${hygiene.courseVersionId}`);
});

test('no sample remains: no samples heading, no form to create one, and the samples are never read', async () => {
  await renderCatalogPage();

  await itemOf(hygiene.title);
  expect(screen.queryByRole('heading', { name: t('samples.title') })).not.toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: t('samples.manage') })).not.toBeInTheDocument();
  expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
  expect(readsOf(fetch, '/api/catalog/samples')).toEqual([]);
  expect(readsOf(fetch, '/api/catalog/permissions/manage')).toEqual([]);
});
