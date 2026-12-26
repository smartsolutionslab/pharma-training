import { render, screen, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { axe } from 'vitest-axe';
import { h } from 'vue';
import { setLanguage } from '@/i18n';
import CourseCardGrid from './CourseCardGrid.vue';

// The grid the three course lists share (#504): cards in a list, one column on a phone and more as its container
// widens; skeleton cards while the first page loads, the empty slot with nothing to show, and below the cards which of
// how many they are (the list's description) with Previous and Next for more than one page, as My courses had them.

interface Item {
  id: string;
  title: string;
}

const itemsOf = (count: number, from = 1): Item[] =>
  Array.from({ length: count }, (_, index) => ({ id: `id-${from + index}`, title: `Schulung ${from + index}` }));

const pagingOf = (items: Item[], page: number, pageSize: number, totalCount: number) => ({
  items,
  page,
  pageSize,
  totalCount,
});

const twenty = itemsOf(20, 21);

/** The grid with the props, each item's card a heading, and the empty slot a sentence. */
function renderGrid(props: Record<string, unknown>) {
  return render(CourseCardGrid, {
    props: { items: [], paging: undefined, pending: false, busy: false, itemKey: (item: Item) => item.id, ...props },
    slots: {
      card: ({ item }: { item: Item }) => h('h3', null, item.title),
      empty: () => h('p', null, 'Nichts zu zeigen.'),
    },
  });
}

test('while the first page loads: a loading status, skeleton cards hidden from screen readers, and no list', () => {
  const { container } = renderGrid({ pending: true });

  const status = screen.getByRole('status');
  expect(status).toHaveTextContent('Wird geladen…');
  expect(status).toHaveClass('sr-only');
  const skeletonCards = Array.from(container.querySelectorAll<HTMLElement>('[aria-hidden="true"]')).filter(
    (element) =>
      element.querySelector('[data-slot="skeleton"]') !== null &&
      element.parentElement?.closest('[aria-hidden="true"]') === null,
  );
  expect(skeletonCards).toHaveLength(4);
  for (const card of skeletonCards) {
    expect(card.querySelector('.aspect-video[data-slot="skeleton"]')).not.toBeNull();
  }
  expect(screen.queryByRole('list')).not.toBeInTheDocument();
  expect(screen.queryByText('Nichts zu zeigen.')).not.toBeInTheDocument();
});

test('each item is a list item of the list, in the order given, rendered by the card slot', () => {
  const items = [
    { id: 'b', title: 'Datenschutz' },
    { id: 'a', title: 'Hygiene in der Apotheke' },
    { id: 'c', title: 'Arzneimittelsicherheit' },
  ];
  renderGrid({ items, paging: pagingOf(items, 1, 20, 3) });

  const list = screen.getByRole('list');
  expect(list.tagName).toBe('UL');
  expect(list).toHaveAttribute('role', 'list');
  const listItems = within(list).getAllByRole('listitem');
  expect(listItems.map((item) => within(item).getByRole('heading', { level: 3 }).textContent)).toEqual([
    'Datenschutz',
    'Hygiene in der Apotheke',
    'Arzneimittelsicherheit',
  ]);
});

test('the list is a grid by the width of its container: one column, then two, three and four', () => {
  const items = itemsOf(3);
  renderGrid({ items, paging: pagingOf(items, 1, 20, 3) });

  const list = screen.getByRole('list');
  expect(list).toHaveClass('grid', 'gap-4', '@md:grid-cols-2', '@3xl:grid-cols-3', '@5xl:grid-cols-4');
  expect(list.closest('.\\@container')).not.toBeNull();
});

test('with nothing to show, the empty slot and no list', () => {
  renderGrid({ items: [], paging: pagingOf([], 1, 20, 0) });

  expect(screen.getByText('Nichts zu zeigen.')).toBeInTheDocument();
  expect(screen.queryByRole('list')).not.toBeInTheDocument();
});

test('the summary of which items of how many describes the list', () => {
  renderGrid({ items: twenty, paging: pagingOf(twenty, 2, 20, 45) });

  const summary = screen.getByText('Einträge 21–40 von 45');
  expect(summary.id).not.toBe('');
  expect(screen.getByRole('list')).toHaveAttribute('aria-describedby', summary.id);
  expect(screen.getByRole('list')).toHaveAccessibleDescription('Einträge 21–40 von 45');
});

test('the summary is worded in English once switched', () => {
  setLanguage('en-GB', { remember: false });
  renderGrid({ items: twenty, paging: pagingOf(twenty, 2, 20, 45) });

  expect(screen.getByRole('list')).toHaveAccessibleDescription('Showing 21–40 of 45');
});

test('one page has no pager', () => {
  const items = itemsOf(3);
  renderGrid({ items, paging: pagingOf(items, 1, 20, 3) });

  expect(screen.queryByRole('navigation')).not.toBeInTheDocument();
});

test('the first of several pages has a pager whose Previous is disabled', () => {
  const items = itemsOf(20);
  renderGrid({ items, paging: pagingOf(items, 1, 20, 45) });

  const pager = screen.getByRole('navigation', { name: 'Seiten' });
  expect(within(pager).getByRole('button', { name: 'Vorherige Seite' })).toBeDisabled();
  expect(within(pager).getByRole('button', { name: 'Nächste Seite' })).toBeEnabled();
});

test('the last of several pages has a pager whose Next is disabled', () => {
  const items = itemsOf(5, 41);
  renderGrid({ items, paging: pagingOf(items, 3, 20, 45) });

  const pager = screen.getByRole('navigation', { name: 'Seiten' });
  expect(within(pager).getByRole('button', { name: 'Vorherige Seite' })).toBeEnabled();
  expect(within(pager).getByRole('button', { name: 'Nächste Seite' })).toBeDisabled();
});

test('Next asks for the page after, Previous for the page before', async () => {
  const user = userEvent.setup();
  const { emitted } = renderGrid({ items: twenty, paging: pagingOf(twenty, 2, 20, 45) });

  await user.click(screen.getByRole('button', { name: 'Nächste Seite' }));
  await user.click(screen.getByRole('button', { name: 'Vorherige Seite' }));

  expect(emitted()['update:page']).toEqual([[3], [1]]);
});

test('between Previous and Next stands which page it is of how many', () => {
  renderGrid({ items: twenty, paging: pagingOf(twenty, 2, 20, 45) });

  expect(within(screen.getByRole('navigation', { name: 'Seiten' })).getByText('Seite 2 von 3')).toBeInTheDocument();
});

test('a page past the end of a single page keeps the way back to it', async () => {
  const user = userEvent.setup();
  const { emitted } = renderGrid({ items: [], paging: pagingOf([], 2, 20, 3) });

  await user.click(screen.getByRole('button', { name: 'Vorherige Seite' }));

  expect(emitted()['update:page']).toEqual([[1]]);
});

test('Previous on a page past the end asks for the last page', async () => {
  const user = userEvent.setup();
  const { emitted } = renderGrid({ items: [], paging: pagingOf([], 9, 20, 45) });

  await user.click(screen.getByRole('button', { name: 'Vorherige Seite' }));

  expect(emitted()['update:page']).toEqual([[3]]);
});

test('while another page loads the list is busy, and its cards stay', () => {
  renderGrid({ items: twenty, paging: pagingOf(twenty, 2, 20, 45), busy: true });

  expect(screen.getByRole('list')).toHaveAttribute('aria-busy', 'true');
  expect(within(screen.getByRole('list')).getAllByRole('listitem')).toHaveLength(20);
});

test('a list that is not loading says nothing of being busy', () => {
  renderGrid({ items: twenty, paging: pagingOf(twenty, 2, 20, 45) });

  expect(screen.getByRole('list')).not.toHaveAttribute('aria-busy');
});

test('the grid with cards and its pager has no accessibility violations axe can find', async () => {
  const { container } = renderGrid({ items: twenty, paging: pagingOf(twenty, 2, 20, 45) });

  expect(screen.getByRole('navigation', { name: 'Seiten' })).toBeInTheDocument();
  expect(await axe(container)).toHaveNoViolations();
});
