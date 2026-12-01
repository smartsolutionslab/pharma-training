import type { LocationQuery } from 'vue-router';
import { z } from 'zod';

/** The largest page the host takes (GET /catalog/courses in openapi.json). */
const lastPage = 21_474_837;

// An invalid page never reaches the host: it is the first page.
const catalogQuerySchema = z.object({
  page: z
    .string()
    .regex(/^[1-9]\d*$/)
    .transform(Number)
    .pipe(z.number().int().max(lastPage))
    .catch(1),
});

/** What the catalog shows: a page, from 1. */
export type CatalogQuery = z.infer<typeof catalogQuerySchema>;

/** The catalog's state from its address, ?page=n; the first page by default. Nothing else in the address is read. */
export function parseCatalogQuery(query: LocationQuery): CatalogQuery {
  return catalogQuerySchema.parse({ page: query.page });
}

/** The address of the catalog's state, without the first page. */
export function toLocationQuery(query: CatalogQuery): LocationQuery {
  const address: LocationQuery = {};
  if (query.page !== 1) {
    address.page = String(query.page);
  }
  return address;
}
