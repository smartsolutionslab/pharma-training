import { useQueryClient } from '@tanstack/vue-query';
import { type MaybeRefOrGetter, toValue } from 'vue';
import {
  getGetEditorialCourseVersionsIdQueryKey,
  useDeleteEditorialCourseVersionsIdThumbnail,
  usePutEditorialCourseVersionsIdDescription,
} from '@/api/generated';
import { reportedByTheScreen } from '@/lib/reportedByTheScreen';

/** What changing a version's details came to: ok, or a failure carrying what the call rejected with (errorText). */
export type DetailsChange = { ok: true } | { ok: false; error: unknown };

/**
 * Sets a version's description and removes its thumbnail (#503). Afterwards the version is stale, also after a
 * refusal: a 409 (not a draft) means the page shows something that is no longer so. refresh() reads it again after a
 * thumbnail was set.
 */
export function useCourseDetails(versionId: MaybeRefOrGetter<string>) {
  const queryClient = useQueryClient();
  const refresh = () =>
    queryClient.invalidateQueries({ queryKey: getGetEditorialCourseVersionsIdQueryKey(toValue(versionId)) });
  // Stale is the version the change was sent for, even when the page shows another one by the time the host answers.
  const mutation = {
    onError: reportedByTheScreen,
    onSettled: (_data: unknown, _error: unknown, variables: { id: string }) =>
      queryClient.invalidateQueries({ queryKey: getGetEditorialCourseVersionsIdQueryKey(variables.id) }),
  };
  const describing = usePutEditorialCourseVersionsIdDescription({ mutation });
  const removing = useDeleteEditorialCourseVersionsIdThumbnail({ mutation });

  const settle = async (change: Promise<unknown>): Promise<DetailsChange> => {
    try {
      await change;
      return { ok: true };
    } catch (error) {
      return { ok: false, error };
    }
  };

  return {
    describe: (description: string) =>
      settle(describing.mutateAsync({ id: toValue(versionId), data: { description } })),
    removeThumbnail: () => settle(removing.mutateAsync({ id: toValue(versionId) })),
    refresh,
    isSaving: describing.isPending,
    isRemoving: removing.isPending,
  };
}
