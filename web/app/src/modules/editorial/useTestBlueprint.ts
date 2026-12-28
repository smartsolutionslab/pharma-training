import { useQueryClient } from '@tanstack/vue-query';
import { type MaybeRefOrGetter, toValue } from 'vue';
import {
  type EditorialBlueprintRequest,
  getGetEditorialCourseVersionsIdQueryKey,
  usePutEditorialCourseVersionsIdBlueprint,
} from '@/api/generated';
import { reportedByTheScreen } from '@/lib/reportedByTheScreen';
import type { Settled } from '@/lib/settle';
import { settleChange } from '@/lib/settleChange';

/**
 * Saves the test's blueprint of the version. Afterwards the version is stale, also after a refusal: a 409 (NotADraft)
 * means the page shows something that is no longer so. Stale is the version it was saved for, even when the page shows
 * another one by the time the host answers.
 */
export function useTestBlueprint(versionId: MaybeRefOrGetter<string>) {
  const queryClient = useQueryClient();
  const saving = usePutEditorialCourseVersionsIdBlueprint({
    mutation: {
      onError: reportedByTheScreen,
      onSettled: (_data, _error, variables) =>
        queryClient.invalidateQueries({ queryKey: getGetEditorialCourseVersionsIdQueryKey(variables.id) }),
    },
  });

  function save(request: EditorialBlueprintRequest): Promise<Settled<undefined>> {
    return settleChange(saving.mutateAsync({ id: toValue(versionId), data: request }));
  }

  return { save, isSaving: saving.isPending };
}
