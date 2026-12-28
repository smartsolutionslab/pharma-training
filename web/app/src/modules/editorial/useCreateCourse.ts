import { getGetEditorialCourseVersionsQueryKey, usePostEditorialCourses } from '@/api/generated';
import { reportedByTheScreen } from '@/lib/reportedByTheScreen';
import { settle } from '@/lib/settle';

/** What starting a course came to: its first version's id, or a failure carrying what the call rejected with. */
export type CreateCourseResult = { ok: true; id: string } | { ok: false; error: unknown };

/**
 * Starts a course (POST /editorial/courses); resolves to its first version's id. Every cached inbox page is then
 * stale, whatever its status and page: the new draft may be on any of them.
 */
export function useCreateCourse() {
  const { mutateAsync, isPending } = usePostEditorialCourses({
    mutation: {
      onError: reportedByTheScreen,
      onSuccess: (_id, _variables, _result, { client }) =>
        client.invalidateQueries({ queryKey: getGetEditorialCourseVersionsQueryKey() }),
    },
  });
  const create = async (title: string): Promise<CreateCourseResult> => {
    const started = await settle(mutateAsync({ data: { title } }));
    return started.ok ? { ok: true, id: started.value } : started;
  };
  return { create, isSaving: isPending };
}
