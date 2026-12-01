import { expect, test } from 'vitest';
import type { LocationQuery } from 'vue-router';
import { parseCatalogQuery, toLocationQuery } from './catalogQuery';

// The catalog (#504) keeps only its page in the address, /catalog?page=2, read with a Zod schema at the edge as My
// courses does: reload and Back keep the page, and whatever the address holds, the page asks the host only for a page
// it takes. Anything else is the first page.

test('an address without a query is the first page', () => {
  expect(parseCatalogQuery({})).toEqual({ page: 1 });
});

test.each([
  [{ page: '2' }, { page: 2 }],
  [{ page: '3' }, { page: 3 }],
] satisfies [LocationQuery, unknown][])('the query %o is %o', (query, expected) => {
  expect(parseCatalogQuery(query)).toEqual(expected);
});

test.each<[LocationQuery[string]]>([['0'], ['-1'], ['abc'], ['1.5'], [''], ['99999999'], [null], [['2', '3']]])(
  'the page %o falls back to 1',
  (page) => {
    expect(parseCatalogQuery({ page })).toEqual({ page: 1 });
  },
);

// The first page is the plain address /catalog, so the page as it first shows has no query.
test.each([
  [{ page: 1 }, {}],
  [{ page: 2 }, { page: '2' }],
  [{ page: 3 }, { page: '3' }],
])('the query %o is the address %o', (query, address) => {
  expect(toLocationQuery(query)).toEqual(address);
});

test.each<LocationQuery>([{ page: '3' }, {}])('the address %o round-trips', (query) => {
  expect(toLocationQuery(parseCatalogQuery(query))).toEqual(query);
});

test('the address keeps nothing but the page', () => {
  expect(parseCatalogQuery({ page: '2', courseVersionId: '0198c1a0-0000-7000-8000-0000000000d1' })).toEqual({
    page: 2,
  });
});
