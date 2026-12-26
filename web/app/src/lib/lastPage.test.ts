import { render } from '@testing-library/vue';
import { expect, test } from 'vitest';
import { defineComponent } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';
import { lastPageInstead, useReplacePage } from './lastPage';

const paged = (count: number, pageSize: number | string, totalCount: number | string) => ({
  items: Array.from({ length: count }, (_, index) => index),
  pageSize,
  totalCount,
});

test.each([
  { why: 'past the end of several pages', page: 9, list: paged(0, 20, 45), last: 3 },
  { why: 'past the end of a single page', page: 2, list: paged(0, 20, 3), last: 1 },
  { why: 'of a list with nothing in it', page: 2, list: paged(0, 20, 0), last: 1 },
  { why: 'past the end of a list whose numbers are strings', page: 9, list: paged(0, '20', '45'), last: 3 },
])('page $page $why gives way to page $last', ({ page, list, last }) => {
  expect(lastPageInstead(page, list)).toBe(last);
});

test.each([
  { why: 'with something to show', page: 3, list: paged(5, 20, 45) },
  { why: 'of an empty list', page: 1, list: paged(0, 20, 0) },
  { why: 'within the list, whose items are gone since it was counted', page: 3, list: paged(0, 20, 45) },
])('page $page $why stays', ({ page, list }) => {
  expect(lastPageInstead(page, list)).toBeUndefined();
});

/** The composable at an address, reached from /start, with the router that holds the address. */
async function replaceAt(entry: string) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/:any(.*)*', component: { render: () => null } }],
  });
  await router.push('/start');
  await router.push(entry);
  const used: { replacePage?: ReturnType<typeof useReplacePage> } = {};
  const probe = defineComponent({
    setup() {
      used.replacePage = useReplacePage();
      return () => null;
    },
  });
  render(probe, { global: { plugins: [router] } });
  if (used.replacePage === undefined) {
    throw new Error('The probe did not set up.');
  }
  return { replacePage: used.replacePage, router };
}

test('the page is replaced in the address, and the rest of the address is kept', async () => {
  const { replacePage, router } = await replaceAt('/invoices?status=open&page=9#results');

  await replacePage(3);

  expect(router.currentRoute.value.fullPath).toBe('/invoices?status=open&page=3#results');
});

test('the first page is not in the address', async () => {
  const { replacePage, router } = await replaceAt('/invoices?page=9&status=open');

  await replacePage(1);

  expect(router.currentRoute.value.fullPath).toBe('/invoices?status=open');
});

test('it is replaced, not pushed: Back leaves the list', async () => {
  const { replacePage, router } = await replaceAt('/invoices?page=9');

  await replacePage(3);
  const left = new Promise((resolve) => router.afterEach(resolve));
  router.back();
  await left;

  expect(router.currentRoute.value.fullPath).toBe('/start');
});
