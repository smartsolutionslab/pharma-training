import { useQueryClient } from '@tanstack/vue-query';
import {
  type AssignComplianceCourseRequest,
  type ComplianceAssignedLearnerDto,
  type ComplianceRefusedLearnerDto,
  getGetCatalogCoursesQueryKey,
  getGetCompliancePharmaciesIdMatrixQueryKey,
  usePostCompliancePharmaciesIdAssignments,
} from '@/api/generated';
import { ApiError } from '@/api/baseApi';
import { type ErrorMessage, errorMessage } from '@/i18n/errorText';
import { reportedByTheScreen } from '@/lib/reportedByTheScreen';
import { useReadMembershipsAgain } from '@/shell/useReadMembershipsAgain';

/** The host's codes for a due date it refuses. */
export type DueDateCode =
  'compliance.due-date-in-the-past' | 'compliance.due-date-too-far' | 'compliance.due-date-missing';

const dueDateCodes: readonly string[] = [
  'compliance.due-date-in-the-past',
  'compliance.due-date-too-far',
  'compliance.due-date-missing',
] satisfies DueDateCode[];

/**
 * What an assignment came to, sorted by what the user can do about it: see who was assigned and who refused (done),
 * fix the due date, choose another course, nothing here at all (notAvailable, by its code), look again and send
 * again (changed), or try again (failed).
 */
export type AssignOutcome =
  | { kind: 'done'; assigned: ComplianceAssignedLearnerDto[]; refused: ComplianceRefusedLearnerDto[] }
  | { kind: 'dueDate'; code: DueDateCode }
  | { kind: 'courseGone' }
  | { kind: 'notAvailable'; message: ErrorMessage }
  | { kind: 'changed' }
  | { kind: 'concurrentSave' }
  | { kind: 'failed' };

function isDueDateCode(code: string): code is DueDateCode {
  return dueDateCodes.includes(code);
}

/**
 * Assigns a course in a pharmacy (POST /compliance/pharmacies/{id}/assignments, #37). A course the host no longer
 * assigns marks every cached catalog page stale, so the course step reads it again. An assignment that assigned someone
 * marks every cached page of the pharmacy's team matrix (#36) stale, so it shows the new cells on the way back. A
 * pharmacy the host does not find for the caller marks their memberships stale, so the shell lets go of it.
 */
export function useAssignCourse() {
  const queryClient = useQueryClient();
  const readMembershipsAgain = useReadMembershipsAgain();
  const { mutateAsync, isPending } = usePostCompliancePharmaciesIdAssignments({
    mutation: { onError: reportedByTheScreen },
  });

  async function refusal(error: unknown): Promise<AssignOutcome> {
    if (!(error instanceof ApiError) || error.status >= 500 || error.failureCode === undefined) {
      return { kind: 'failed' };
    }
    const code = error.failureCode;
    if (isDueDateCode(code)) {
      return { kind: 'dueDate', code };
    }
    switch (code) {
      case 'compliance.course-retired':
      case 'compliance.course-not-found':
        await queryClient.invalidateQueries({ queryKey: getGetCatalogCoursesQueryKey() });
        return { kind: 'courseGone' };
      case 'compliance.capability-missing':
      case 'compliance.pharmacy-not-found':
        // The pharmacy is gone, or the caller is no member any more: the memberships are read again, so the shell lets
        // go of it and it is not offered again (#691), as the team matrix does.
        if (code === 'compliance.pharmacy-not-found') {
          void readMembershipsAgain();
        }
        return {
          kind: 'notAvailable',
          message: errorMessage(error, 'compliance.assign.notAllowed', {
            overrides: { 'compliance.capability-missing': 'compliance.assign.notAllowed' },
          }),
        };
      case 'compliance.assignments-changed':
      case 'already-exists':
        return { kind: 'changed' };
      case 'compliance.concurrent-save':
        return { kind: 'concurrentSave' };
      default:
        return { kind: 'failed' };
    }
  }

  async function assign(pharmacyId: string, request: AssignComplianceCourseRequest): Promise<AssignOutcome> {
    try {
      const { assigned, refused } = await mutateAsync({ id: pharmacyId, data: request });
      if (assigned.length > 0) {
        await queryClient.invalidateQueries({ queryKey: getGetCompliancePharmaciesIdMatrixQueryKey(pharmacyId) });
      }
      return { kind: 'done', assigned, refused };
    } catch (error) {
      return refusal(error);
    }
  }

  return { assign, isAssigning: isPending };
}
