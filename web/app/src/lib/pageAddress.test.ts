import { render } from '@testing-library/vue';
import { expect, test } from 'vitest';
import { defineComponent } from 'vue';
import { createMemoryHistory, createRouter, type LocationQueryRaw } from 'vue-router';
import { usePageAddress } from './paging';

// What the project's lists rely on in the generated usePageAddress and its own test does not say.

async function addressAt(query: LocationQueryRaw) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/:any(.*)*', component: { render: () => null } }],
  });
  await router.push({ path: '/list', query });
  const used: { address?: ReturnType<typeof usePageAddress> } = {};
  const probe = defineComponent({
    setup() {
      used.address = usePageAddress();
      return () => null;
    },
  });
  render(probe, { global: { plugins: [router] } });
  if (used.address === undefined) {
    throw new Error('The probe did not set up.');
  }
  return { address: used.address, router };
}

// The host takes a page from 1 to 21,474,837 (openapi.json), a whole number.
test.each([
  { page: '2', read: 2 },
  { page: '3', read: 3 },
  { page: '21474837', read: 21_474_837 },
])('the page $page is read as it is', async ({ page, read }) => {
  const { address } = await addressAt({ page });

  expect(address.page.value).toBe(read);
});

test.each([['0'], ['-1'], ['abc'], ['1.5'], ['2e3'], [''], ['99999999'], ['21474838'], [null], [['2', '3']]])(
  'the page %o is read as the first',
  async (page) => {
    const { address } = await addressAt({ page });

    expect(address.page.value).toBe(1);
  },
);

test('an address without a query is the first page', async () => {
  const { address } = await addressAt({});

  expect(address.page.value).toBe(1);
});

test('the first page leaves no page in the address, any other its number', async () => {
  const { address, router } = await addressAt({ page: '3' });

  await address.goToPage(1);
  expect(router.currentRoute.value.query).toEqual({});

  await address.goToPage(2);
  expect(router.currentRoute.value.query).toEqual({ page: '2' });
});
