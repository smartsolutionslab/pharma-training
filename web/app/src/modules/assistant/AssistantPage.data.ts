import type { MyPharmacyDto } from '@/api/generated';

// The example data AssistantPage's axe check shows the page with, by hook of the generated client. The page asks the
// host one thing, the user's pharmacies (GET /organisation/pharmacies/mine), for the one its agent works in; its agent
// panel streams over AG-UI, outside the generated client, and starts empty.
const pharmacy: MyPharmacyDto = {
  id: '0198c1a0-0000-7000-8000-0000000000a1',
  name: 'Apotheke am Markt',
  membershipId: '0198c1a0-0000-7000-8000-0000000000b1',
  role: 'Manager',
  jobFunction: 'Pharmacist',
  canManageMembers: true,
  canAssignCourses: true,
};

export const examples: Record<string, unknown> = {
  useGetOrganisationPharmaciesMine: { items: [pharmacy], totalCount: 1, page: 1, pageSize: 100 },
};

// A user in no pharmacy yet: the agent then works in none.
export const emptyExamples: Record<string, unknown> = {
  useGetOrganisationPharmaciesMine: { items: [], totalCount: 0, page: 1, pageSize: 100 },
};
