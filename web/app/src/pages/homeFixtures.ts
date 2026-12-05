import type { User } from 'oidc-client-ts';
import { computed } from 'vue';
import type {
  ComplianceMatrixDto,
  ComplianceMyAssignmentDto,
  EditorialCourseVersionSummaryDto,
  MyPharmacyDto,
} from '@/api/generated';
import type { Auth } from '@/auth/useAuth';

// The start page's tests (#614) share the realm's local users and the host they talk to. The host answers what
// GET /compliance/me/assignments, GET /compliance/pharmacies/{id}/matrix and GET /editorial/course-versions would, from
// the state a test gives it; the memberships come from the test's own stand-in for useMyPharmacies.

export type Fetch = (input: RequestInfo | URL, init?: RequestInit) => Promise<Response>;

/**
 * The ID tokens Keycloak issues the realm's local users (src/AppHost/realms/realm.json): developer holds the realm role
 * manager, editor the realm role editor; employee-a and visitor hold none.
 */
export const users = {
  'employee-a': { preferred_username: 'employee-a' },
  developer: { preferred_username: 'developer', realm_access: { roles: ['manager'] } },
  editor: { preferred_username: 'editor', realm_access: { roles: ['editor'] } },
  visitor: { preferred_username: 'visitor' },
};

export type LocalUser = keyof typeof users;

/** useAuth() as the page sees it: the local user signed in, with the claims of their ID token. */
export function signedInAs(user: LocalUser): Auth {
  return {
    user: computed(() => ({ profile: users[user] }) as unknown as User),
    isAuthenticated: computed(() => true),
    isLoading: computed(() => false),
    error: computed(() => null),
    activeNavigator: computed(() => null),
    signinRedirect: () => Promise.resolve(),
    signoutRedirect: () => Promise.resolve(),
  };
}

/** employee-a's membership: an employee of the Apotheke am Dom, who may neither manage members nor assign courses. */
export const dom: MyPharmacyDto = {
  id: '0198c1a0-0000-7000-8000-0000000000a2',
  name: 'Apotheke am Dom',
  membershipId: '0198c1a0-0000-7000-8000-0000000000b2',
  role: 'Employee',
  jobFunction: 'Pta',
  canManageMembers: false,
  canAssignCourses: false,
};

/** developer's membership: the manager of the Apotheke am Markt. */
export const markt: MyPharmacyDto = {
  id: '0198c1a0-0000-7000-8000-0000000000a1',
  name: 'Apotheke am Markt',
  membershipId: '0198c1a0-0000-7000-8000-0000000000b1',
  role: 'Manager',
  jobFunction: 'Pharmacist',
  canManageMembers: true,
  canAssignCourses: true,
};

const assignment = (
  number: number,
  courseTitle: string,
  state: ComplianceMyAssignmentDto['state'],
  dueDate: string,
): ComplianceMyAssignmentDto => ({
  assignmentId: `0198c1a0-0000-7000-8000-0000000000d${number}`,
  courseId: `0198c1a0-0000-7000-8000-0000000000c${number}`,
  courseTitle,
  state,
  dueDate,
  startCourseVersionId: `0198c1a0-0000-7000-8000-0000000000e${number}`,
  continuesSession: state === 'InProgress',
  description: null,
  thumbnailUrl: null,
});

/** The caller's open courses in the host's order: overdue first, then by due date. */
export const myCourses: ComplianceMyAssignmentDto[] = [
  assignment(1, 'Hygiene in der Apotheke', 'Overdue', '2026-11-20'),
  assignment(2, 'Notfallmanagement', 'InProgress', '2026-12-15'),
  assignment(3, 'Arzneimittelsicherheit', 'Open', '2027-01-10'),
];

/** The team matrix's tally as the host answers it, without its rows: the start page reads only the figures. */
export function matrixOf(assignments: number, open: number, overdue: number): ComplianceMatrixDto {
  return {
    courses: [],
    members: { items: [], totalCount: 3, page: 1, pageSize: 1 },
    assignments,
    compliantAssignments: assignments - overdue,
    overdueAssignments: overdue,
    openAssignments: open,
    complianceRate: assignments === 0 ? null : (assignments - overdue) / assignments,
  };
}

const version = (
  number: number,
  title: string,
  status: EditorialCourseVersionSummaryDto['status'],
): EditorialCourseVersionSummaryDto => ({
  id: `0198c1a0-0000-7000-8000-0000000000f${number}`,
  courseId: `0198c1a0-0000-7000-8000-0000000000c${number}`,
  number: 1,
  title,
  status,
});

export const drafts: EditorialCourseVersionSummaryDto[] = [
  version(1, 'Kennzeichnung von Rezepturen', 'Draft'),
  version(2, 'Lagerung von Impfstoffen', 'Draft'),
];
export const inReview: EditorialCourseVersionSummaryDto[] = [version(3, 'Datenschutz in der Offizin', 'InReview')];

/** What the host holds; a test changes it before rendering. */
export interface HomeHost {
  myCourses: ComplianceMyAssignmentDto[];
  matrix: ComplianceMatrixDto;
  drafts: EditorialCourseVersionSummaryDto[];
  inReview: EditorialCourseVersionSummaryDto[];
  /** Whether the host answers at all; a host that does not leaves every request on its way. */
  answers: boolean;
}

export function homeHost(): HomeHost {
  return { myCourses, matrix: matrixOf(5, 3, 1), drafts, inReview, answers: true };
}

const never = () => new Promise<Response>(() => undefined);

/** The host's answer to a request, by its path; a request for anything else never comes back. */
export function answering(host: HomeHost): Fetch {
  return async (input) => {
    if (!host.answers) {
      return never();
    }
    const url = new URL(String(input), 'http://localhost');
    const paged = <T>(items: T[]) =>
      Response.json({
        items: items.slice(0, Number(url.searchParams.get('pageSize') ?? 20)),
        totalCount: items.length,
        page: 1,
        pageSize: Number(url.searchParams.get('pageSize') ?? 20),
      });
    if (url.pathname === '/api/compliance/me/assignments') {
      return paged(host.myCourses);
    }
    if (/^\/api\/compliance\/pharmacies\/[^/]+\/matrix$/.test(url.pathname)) {
      return Response.json(host.matrix);
    }
    if (url.pathname === '/api/editorial/course-versions') {
      return paged(url.searchParams.get('status') === 'InReview' ? host.inReview : host.drafts);
    }
    return never();
  };
}
