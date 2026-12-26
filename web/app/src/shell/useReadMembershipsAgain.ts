import { useQueryClient } from '@tanstack/vue-query';
import { getGetOrganisationPharmaciesMineQueryKey } from '@/api/generated';

/**
 * Reads the caller's memberships again after a change of them, or once the host says one is gone: the shell then lets
 * go of a pharmacy they no longer hold. What it returns resolves once they have been read, refused or not.
 */
export function useReadMembershipsAgain(): () => Promise<void> {
  const queryClient = useQueryClient();
  return () => queryClient.invalidateQueries({ queryKey: getGetOrganisationPharmaciesMineQueryKey() });
}
