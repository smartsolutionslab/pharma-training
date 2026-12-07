// The example data the start page's axe check shows it with, by hook of the generated client: in examples with data,
// in emptyExamples with nothing to show. A hook without an example answers as if its request were still on its way.

/** The developer's membership (GET /organisation/pharmacies/mine): the manager of the Apotheke am Markt. */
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

/** One of the caller's open courses, as GET /compliance/me/assignments names it. */
const assignment = (number: number, courseTitle: string, state: string, dueDate: string) => ({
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

/** The caller's open courses in the host's order, overdue first, in each state an open course has. */
const myCourses = {
  items: [
    assignment(1, 'Hygiene in der Apotheke', 'Overdue', '2026-11-20'),
    assignment(2, 'Datenschutz', 'Locked', '2026-12-01'),
    assignment(3, 'Notfallmanagement', 'InProgress', '2026-12-15'),
    assignment(4, 'Arzneimittelsicherheit', 'Open', '2027-01-10'),
  ],
  totalCount: 6,
  page: 1,
  pageSize: 5,
};

/** The team matrix's figures (GET /compliance/pharmacies/{id}/matrix), without its rows: the page reads the tally. */
const matrix = (assignments: number, open: number, overdue: number) => ({
  courses: [],
  members: { items: [], totalCount: 3, page: 1, pageSize: 1 },
  assignments,
  compliantAssignments: assignments - overdue,
  overdueAssignments: overdue,
  openAssignments: open,
  complianceRate: assignments === 0 ? null : (assignments - overdue) / assignments,
});

/** Course versions in the editorial inbox (GET /editorial/course-versions); both statuses answer the same here. */
const versions = {
  items: [
    {
      id: '0198c1a0-0000-7000-8000-0000000000f1',
      courseId: '0198c1a0-0000-7000-8000-0000000000c1',
      number: 2,
      title: 'Kennzeichnung von Rezepturen',
      status: 'Draft',
    },
    {
      id: '0198c1a0-0000-7000-8000-0000000000f2',
      courseId: '0198c1a0-0000-7000-8000-0000000000c2',
      number: 1,
      title: 'Lagerung von Impfstoffen',
      status: 'Draft',
    },
  ],
  totalCount: 2,
  page: 1,
  pageSize: 5,
};

export const examples: Record<string, unknown> = {
  useGetOrganisationPharmaciesMine: memberships,
  useGetComplianceMeAssignments: myCourses,
  useGetCompliancePharmaciesIdMatrix: matrix(9, 5, 2),
  useGetEditorialCourseVersions: versions,
};

export const emptyExamples: Record<string, unknown> = {
  useGetOrganisationPharmaciesMine: memberships,
  useGetComplianceMeAssignments: { items: [], totalCount: 0, page: 1, pageSize: 5 },
  useGetCompliancePharmaciesIdMatrix: matrix(0, 0, 0),
  useGetEditorialCourseVersions: { items: [], totalCount: 0, page: 1, pageSize: 5 },
};

/**
 * A conversation with the assistant (#617), as POST /agents/assistant streams it over AG-UI, outside the generated
 * client: the agent calls a tool, reads its result and answers. The axe check sends a message and plays these events back.
 */
export const assistantRun: object[] = [
  { type: 'RUN_STARTED', threadId: 'thread-1', runId: 'run-1' },
  {
    type: 'TOOL_CALL_START',
    toolCallId: 'call-1',
    toolCallName: 'search_course_content',
    parentMessageId: 'message-1',
  },
  { type: 'TOOL_CALL_ARGS', toolCallId: 'call-1', delta: JSON.stringify({ question: 'Was ist offen?' }) },
  { type: 'TOOL_CALL_END', toolCallId: 'call-1' },
  { type: 'TOOL_CALL_RESULT', messageId: 'result-1', toolCallId: 'call-1', content: '{"passages":[]}', role: 'tool' },
  { type: 'TEXT_MESSAGE_START', messageId: 'answer-1', role: 'assistant' },
  {
    type: 'TEXT_MESSAGE_CONTENT',
    messageId: 'answer-1',
    delta: 'Ihnen sind vier Schulungen offen; Hygiene in der Apotheke ist überfällig.',
  },
  { type: 'TEXT_MESSAGE_END', messageId: 'answer-1' },
  { type: 'RUN_FINISHED', threadId: 'thread-1', runId: 'run-1' },
];
