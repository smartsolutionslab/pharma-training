import { useQueryClient } from '@tanstack/vue-query';
import { computed, type MaybeRefOrGetter, toValue } from 'vue';
import {
  type EditorialQuestionRequest,
  getGetEditorialCourseVersionsIdQueryKey,
  useDeleteEditorialCourseVersionsIdQuestionsQuestionId,
  usePostEditorialCourseVersionsIdQuestions,
  usePostEditorialCourseVersionsIdQuestionsQuestionIdApprove,
  usePutEditorialCourseVersionsIdQuestionsQuestionId,
} from '@/api/generated';
import { reportedByTheScreen } from '@/lib/reportedByTheScreen';
import { settleChange } from '@/lib/settleChange';

/**
 * Adds, replaces, deletes and approves a question of the version's test. Afterwards the version is stale, also after a
 * refusal: a 409 (NotADraft) means the page shows something that is no longer so.
 */
export function useQuestionMutations(versionId: MaybeRefOrGetter<string>) {
  const queryClient = useQueryClient();
  const mutation = {
    onError: reportedByTheScreen,
    onSettled: (_data: unknown, _error: unknown, variables: { id: string }) =>
      queryClient.invalidateQueries({ queryKey: getGetEditorialCourseVersionsIdQueryKey(variables.id) }),
  };
  const adding = usePostEditorialCourseVersionsIdQuestions({ mutation });
  const replacing = usePutEditorialCourseVersionsIdQuestionsQuestionId({ mutation });
  const removing = useDeleteEditorialCourseVersionsIdQuestionsQuestionId({ mutation });
  const approving = usePostEditorialCourseVersionsIdQuestionsQuestionIdApprove({ mutation });

  return {
    add: (request: EditorialQuestionRequest) =>
      settleChange(adding.mutateAsync({ id: toValue(versionId), data: request })),
    replace: (questionId: string, request: EditorialQuestionRequest) =>
      settleChange(replacing.mutateAsync({ id: toValue(versionId), questionId, data: request })),
    remove: (questionId: string) => settleChange(removing.mutateAsync({ id: toValue(versionId), questionId })),
    /** Approves the question: in a draft or in review; the host checks its options (422) and a second approval (409). */
    approve: (questionId: string) => settleChange(approving.mutateAsync({ id: toValue(versionId), questionId })),
    isSaving: computed(() => adding.isPending.value || replacing.isPending.value),
    isRemoving: removing.isPending,
    isApproving: approving.isPending,
  };
}
