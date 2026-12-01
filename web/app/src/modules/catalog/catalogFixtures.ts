import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { render } from '@testing-library/vue';
import { createPinia, type Pinia } from 'pinia';
import { createMemoryHistory } from 'vue-router';
import type { CatalogCourseDto, MyPharmacyDto } from '@/api/generated';
import { createAppRouter } from '@/router';
import CatalogPage from './CatalogPage.vue';

// The catalog page's tests (#504) share the host they talk to and the way to the page. The host answers what
// GET /organisation/pharmacies/mine and GET /catalog/courses would, from the state a test gives it, paging the courses
// by the request's page and pageSize as the catalog does (newest first; the answers here are in that order).

export type Fetch = (input: RequestInfo | URL, init?: RequestInit) => Promise<Response>;

/** A manager of the Apotheke am Markt, who may assign courses there. */
export const manager: MyPharmacyDto = {
  id: '0198c1a0-0000-7000-8000-0000000000a1',
  name: 'Apotheke am Markt',
  membershipId: '0198c1a0-0000-7000-8000-0000000000b1',
  role: 'Manager',
  jobFunction: 'Pharmacist',
  canManageMembers: true,
  canAssignCourses: true,
};

/** A manager of the same pharmacy who may manage its members but not assign courses: the shell lets them in. */
export const membersOnly: MyPharmacyDto = { ...manager, canAssignCourses: false };

/** A course version's thumbnail as Catalog signs it (ADR 0051): the blob's path, and a query that differs each time. */
export function thumbnailOf(courseVersionId: string, signature = 'first') {
  return `https://pharmatraining.blob.core.windows.net/catalog/course-versions/${courseVersionId}/thumbnail.png?sv=2025-05-05&se=2026-12-01T09%3A15%3A00Z&sr=b&sp=r&rscd=attachment&sig=${signature}`;
}

/** With a description and a thumbnail. */
export const hygiene: CatalogCourseDto = {
  courseId: '0198c1a0-0000-7000-8000-0000000000c1',
  courseVersionId: '0198c1a0-0000-7000-8000-0000000000d1',
  versionNumber: 2,
  title: 'Hygiene in der Apotheke',
  validityMonths: 12,
  description: 'Hände, Flächen und Geräte: wie die Apotheke Keime fernhält.',
  thumbnailUrl: thumbnailOf('0198c1a0-0000-7000-8000-0000000000d1'),
};

/** With a description, without a thumbnail. */
export const labelling: CatalogCourseDto = {
  courseId: '0198c1a0-0000-7000-8000-0000000000c2',
  courseVersionId: '0198c1a0-0000-7000-8000-0000000000d2',
  versionNumber: 1,
  title: 'Kennzeichnung von Rezepturen',
  validityMonths: 24,
  description: 'Was auf das Etikett einer Rezeptur gehört.',
  thumbnailUrl: null,
};

/** Stored before #509: neither a description nor a thumbnail. */
export const narcotics: CatalogCourseDto = {
  courseId: '0198c1a0-0000-7000-8000-0000000000c3',
  courseVersionId: '0198c1a0-0000-7000-8000-0000000000d3',
  versionNumber: 3,
  title: 'Betäubungsmittel',
  validityMonths: 1,
  description: null,
  thumbnailUrl: null,
};

/** The published courses, in the catalog's order. */
export const published = [hygiene, labelling, narcotics];

/** Courses 01 to n, as the catalog pages them. */
export function manyCourses(count: number): CatalogCourseDto[] {
  return Array.from({ length: count }, (_, index) => {
    const number = String(index + 1).padStart(2, '0');
    return {
      courseId: `0198c1a0-0000-7000-8002-0000000000${number}`,
      courseVersionId: `0198c1a0-0000-7000-8003-0000000000${number}`,
      versionNumber: 1,
      title: `Schulung ${number}`,
      validityMonths: 12,
      description: null,
      thumbnailUrl: null,
    };
  });
}

/** What the fake host answers; a test changes it before or while the page asks. */
export interface CatalogHost {
  memberships: MyPharmacyDto[];
  courses: CatalogCourseDto[];
  /** The catalog's answer when it is not a page of the courses: a failure, or one that never comes. */
  catalog?: (url: URL) => Promise<Response>;
}

export function catalogHost(): CatalogHost {
  return { memberships: [manager], courses: published };
}

/** An answer that never comes: the page stays as it is while it waits. */
export const never = () => new Promise<Response>(() => undefined);

export const minePath = '/api/organisation/pharmacies/mine';
export const coursesPath = '/api/catalog/courses';

function page<T>(items: T[], url: URL, defaultSize: number) {
  const pageNumber = Number(url.searchParams.get('page') ?? '1');
  const pageSize = Number(url.searchParams.get('pageSize') ?? String(defaultSize));
  const start = (pageNumber - 1) * pageSize;
  return Response.json({
    items: items.slice(start, start + pageSize),
    totalCount: items.length,
    page: pageNumber,
    pageSize,
  });
}

/** The host as the generated client reaches it under /api, answering from the state. */
export function answering(host: CatalogHost): Fetch {
  return async (input, init) => {
    const url = new URL(String(input), 'http://localhost');
    const method = init?.method ?? 'GET';
    if (method === 'GET' && url.pathname === minePath) {
      return page(host.memberships, url, 100);
    }
    if (method === 'GET' && url.pathname === coursesPath) {
      return host.catalog === undefined ? page(host.courses, url, 20) : host.catalog(url);
    }
    return new Response('', { status: 404 });
  };
}

/** The GET requests the host received at a path, by their query. */
export function readsOf(host: { mock: { calls: Parameters<Fetch>[] } }, pathname: string) {
  return host.mock.calls
    .filter(([, init]) => (init?.method ?? 'GET') === 'GET')
    .map(([input]) => new URL(String(input), 'http://localhost'))
    .filter((url) => url.pathname === pathname)
    .map((url) => Object.fromEntries(url.searchParams));
}

/** The request the page sends for a page of the catalog: the page and 20 a page. */
export const readOf = (pageNumber = 1) => ({ page: String(pageNumber), pageSize: '20' });

/**
 * The page at an address (/catalog unless a test says otherwise), reached from another if a test says so, with a Pinia
 * and a query client of its own that does not retry, so a failure shows at once. The page reads the current pharmacy
 * from the memberships, as the shell does.
 */
export async function renderCatalogPage(options: { address?: string; from?: string; pinia?: Pinia } = {}) {
  const router = createAppRouter(createMemoryHistory());
  if (options.from !== undefined) {
    await router.push(options.from);
  }
  await router.push(options.address ?? '/catalog');
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  const pinia = options.pinia ?? createPinia();
  render(CatalogPage, { global: { plugins: [router, pinia, [VueQueryPlugin, { queryClient }]] } });
  return { router, queryClient, pinia };
}
