import { type LocationQuery, useRoute, useRouter } from 'vue-router';

/** A list's page as the host answers it, whose numbers may be strings. */
interface Paged {
  items: readonly unknown[];
  pageSize: number | string;
  totalCount: number | string;
}

/** The last page of a list asked for a page past its end, the first of an empty one; undefined where the page may stay. */
export function lastPageInstead(page: number, { items, pageSize, totalCount }: Paged): number | undefined {
  const last = Math.max(1, Math.ceil(Number(totalCount) / Number(pageSize)));
  return items.length === 0 && page > last ? last : undefined;
}

/**
 * Puts another page in the address in place of the one there, and keeps the rest of the address, as `usePageAddress`
 * does. Replaced, not pushed: Back leaves the list instead of returning to a page that shows nothing.
 */
export function useReplacePage(): (page: number) => Promise<unknown> {
  const route = useRoute();
  const router = useRouter();
  return (page) => {
    const query: LocationQuery = Object.fromEntries(Object.entries(route.query).filter(([key]) => key !== 'page'));
    if (page !== 1) {
      query.page = String(page);
    }
    return router.replace({ query, hash: route.hash });
  };
}
