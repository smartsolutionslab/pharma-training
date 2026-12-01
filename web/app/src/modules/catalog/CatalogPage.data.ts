// The example data CatalogPage's axe check shows the page with, by hook of the generated client: in examples
// with data, in emptyExamples with nothing to show. A hook without an example answers as if its request were still on
// its way.

/** A manager who may assign courses in the current pharmacy (GET /organisation/pharmacies/mine): the Assign links show. */
const memberships = {
  items: [
    {
      id: '0198c1a0-0000-7000-8000-0000000000a1',
      name: 'Apotheke am Markt',
      membershipId: '0198c1a0-0000-7000-8000-0000000000b1',
      role: 'Manager',
      jobFunction: 'Pharmacist',
      canManageMembers: true,
      canAssignCourses: true,
    },
  ],
  totalCount: 1,
  page: 1,
  pageSize: 100,
};

// The catalog (GET /catalog/courses): a page of a longer list, so the pager shows; one course with a description and a
// thumbnail (as Catalog signs it, ADR 0051), one with a description only, one with neither (stored before #509).
export const examples: Record<string, unknown> = {
  useGetOrganisationPharmaciesMine: memberships,
  useGetCatalogCourses: {
    items: [
      {
        courseId: '0198c1a0-0000-7000-8000-0000000000c1',
        courseVersionId: '0198c1a0-0000-7000-8000-0000000000d1',
        versionNumber: 2,
        title: 'Hygiene in der Apotheke',
        validityMonths: 12,
        description: 'Hände, Flächen und Geräte: wie die Apotheke Keime fernhält.',
        thumbnailUrl:
          'https://pharmatraining.blob.core.windows.net/catalog/course-versions/0198c1a0-0000-7000-8000-0000000000d1/thumbnail.png?sv=2025-05-05&sr=b&sp=r&rscd=attachment&sig=example',
      },
      {
        courseId: '0198c1a0-0000-7000-8000-0000000000c2',
        courseVersionId: '0198c1a0-0000-7000-8000-0000000000d2',
        versionNumber: 1,
        title: 'Kennzeichnung von Rezepturen',
        validityMonths: 24,
        description: 'Was auf das Etikett einer Rezeptur gehört.',
        thumbnailUrl: null,
      },
      {
        courseId: '0198c1a0-0000-7000-8000-0000000000c3',
        courseVersionId: '0198c1a0-0000-7000-8000-0000000000d3',
        versionNumber: 3,
        title: 'Betäubungsmittel',
        validityMonths: 1,
        description: null,
        thumbnailUrl: null,
      },
    ],
    totalCount: 23,
    page: 2,
    pageSize: 20,
  },
};

export const emptyExamples: Record<string, unknown> = {
  useGetOrganisationPharmaciesMine: memberships,
  useGetCatalogCourses: { items: [], totalCount: 0, page: 1, pageSize: 20 },
};
