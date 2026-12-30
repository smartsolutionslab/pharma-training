import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { cleanup, render, waitFor } from '@testing-library/vue';
import { afterEach, expect, test, vi } from 'vitest';
import { defineComponent, onMounted } from 'vue';
import { getGetOrganisationPharmaciesIdQueryKey, type MyPharmacyDto } from '@/api/generated';
import { useMyPharmacies } from './useMyPharmacies';
import { useReadMembershipsAgain } from './useReadMembershipsAgain';

// The host, as GET /organisation/pharmacies/mine reaches it through the API client.
const host = vi.fn<(input: RequestInfo | URL, init?: RequestInit) => Promise<Response>>();
vi.stubGlobal('fetch', host);
afterEach(() => host.mockReset());
afterEach(cleanup);

const markt: MyPharmacyDto = {
  id: '0198c1a0-0000-7000-8000-0000000000a1',
  name: 'Apotheke am Markt',
  membershipId: '0198c1a0-0000-7000-8000-0000000000b1',
  role: 'Manager',
  jobFunction: 'Pharmacist',
  canManageMembers: true,
  canAssignCourses: true,
};
const answer = (items: unknown[]) => Response.json({ items, totalCount: items.length, page: 1, pageSize: 100 });

function renderMemberships() {
  const used: { pharmacies?: ReturnType<typeof useMyPharmacies>; readAgain?: () => Promise<void> } = {};
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const Memberships = defineComponent({
    setup() {
      const pharmacies = useMyPharmacies();
      const readAgain = useReadMembershipsAgain();
      onMounted(() => Object.assign(used, { pharmacies, readAgain }));
      return () => null;
    },
  });
  render(Memberships, { global: { plugins: [[VueQueryPlugin, { queryClient }]] } });
  const { pharmacies, readAgain } = used;
  if (pharmacies === undefined || readAgain === undefined) {
    throw new Error('The component did not set up.');
  }
  return { pharmacies, readAgain, queryClient };
}

test('the memberships shown are asked of the host again, and awaiting it waits for the answer', async () => {
  host.mockResolvedValueOnce(answer([markt])).mockResolvedValueOnce(answer([]));
  const { pharmacies, readAgain } = renderMemberships();
  await waitFor(() => expect(pharmacies.data.value?.items).toEqual([markt]));

  await readAgain();

  expect(host).toHaveBeenCalledTimes(2);
  expect(pharmacies.data.value?.items).toEqual([]);
});

test('a read again that is refused does not reject and keeps the memberships shown', async () => {
  host.mockResolvedValueOnce(answer([markt])).mockResolvedValueOnce(new Response('No.', { status: 500 }));
  const { pharmacies, readAgain } = renderMemberships();
  await waitFor(() => expect(pharmacies.data.value?.items).toEqual([markt]));

  await expect(readAgain()).resolves.toBeUndefined();

  expect(pharmacies.data.value?.items).toEqual([markt]);
});

test("a pharmacy's own query is not read again", async () => {
  host.mockResolvedValue(answer([markt]));
  const { pharmacies, readAgain, queryClient } = renderMemberships();
  await waitFor(() => expect(pharmacies.data.value?.items).toEqual([markt]));
  const one = getGetOrganisationPharmaciesIdQueryKey(markt.id);
  queryClient.setQueryData(one, markt);

  await readAgain();

  expect(queryClient.getQueryState(one)?.isInvalidated).toBe(false);
});
