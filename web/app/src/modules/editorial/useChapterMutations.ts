import { useQueryClient } from '@tanstack/vue-query';
import { computed, type MaybeRefOrGetter, toValue } from 'vue';
import {
  type EditorialChapterRequest,
  getGetEditorialCourseVersionsIdQueryKey,
  useDeleteEditorialCourseVersionsIdChaptersChapterId,
  usePostEditorialCourseVersionsIdChapters,
  usePutEditorialCourseVersionsIdChaptersChapterId,
} from '@/api/generated';
import { reportedByTheScreen } from '@/lib/reportedByTheScreen';
import { settleChange } from '@/lib/settleChange';

/**
 * Adds, replaces and deletes a chapter of the version. Afterwards the version is stale, also after a refusal: a 409
 * (NotADraft, a lost race) means the page shows something that is no longer so. Stale is the version the change was
 * sent for, even when the page shows another one by the time the host answers.
 */
export function useChapterMutations(versionId: MaybeRefOrGetter<string>) {
  const queryClient = useQueryClient();
  const mutation = {
    onError: reportedByTheScreen,
    onSettled: (_data: unknown, _error: unknown, variables: { id: string }) =>
      queryClient.invalidateQueries({ queryKey: getGetEditorialCourseVersionsIdQueryKey(variables.id) }),
  };
  const adding = usePostEditorialCourseVersionsIdChapters({ mutation });
  const replacing = usePutEditorialCourseVersionsIdChaptersChapterId({ mutation });
  const removing = useDeleteEditorialCourseVersionsIdChaptersChapterId({ mutation });

  return {
    add: (request: EditorialChapterRequest) =>
      settleChange(adding.mutateAsync({ id: toValue(versionId), data: request })),
    replace: (chapterId: string, request: EditorialChapterRequest) =>
      settleChange(replacing.mutateAsync({ id: toValue(versionId), chapterId, data: request })),
    remove: (chapterId: string) => settleChange(removing.mutateAsync({ id: toValue(versionId), chapterId })),
    isSaving: computed(() => adding.isPending.value || replacing.isPending.value),
  };
}
