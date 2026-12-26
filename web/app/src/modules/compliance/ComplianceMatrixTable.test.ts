import { render, screen, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { t } from '@/i18n';
import ComplianceMatrixTable from './ComplianceMatrixTable.vue';
import { now } from './matrixFixtures';

/** The matrix with the page of a team of totalCount members, 50 to a page; its rows do not matter to the pager. */
const renderTable = (page: number, totalCount: number) =>
  render(ComplianceMatrixTable, {
    props: {
      columns: [],
      rows: [],
      paging: { items: [], page, pageSize: 50, totalCount },
      pending: false,
      busy: false,
      today: now,
    },
  });

test('between Previous and Next stands which page it is of how many', () => {
  renderTable(2, 120);

  expect(within(screen.getByRole('navigation', { name: 'Seiten' })).getByText('Seite 2 von 3')).toBeInTheDocument();
});

test.each([
  { page: 2, totalCount: 3, last: 1 },
  { page: 9, totalCount: 120, last: 3 },
])(
  'on page $page of $last, past the end, Previous asks for page $last and moves the focus to the region',
  async ({ page, totalCount, last }) => {
    const user = userEvent.setup();
    const { emitted } = renderTable(page, totalCount);

    await user.click(screen.getByRole('button', { name: 'Vorherige Seite' }));

    expect(emitted()['update:page']).toEqual([[last]]);
    expect(screen.getByRole('region', { name: t('compliance.matrix.table.label') })).toHaveFocus();
  },
);
