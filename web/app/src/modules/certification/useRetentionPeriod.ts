import { useQueryClient } from '@tanstack/vue-query';
import { computed, type MaybeRefOrGetter, toValue } from 'vue';
import { ApiError } from '@/api/baseApi';
import {
  getGetCertificationPharmaciesIdRetentionPeriodQueryKey,
  useGetCertificationPharmaciesIdRetentionPeriod,
  usePutCertificationPharmaciesIdRetentionPeriod,
} from '@/api/generated';
import { reportedByTheScreen } from '@/lib/reportedByTheScreen';
import type { Settled } from '@/lib/settle';
import { settleChange } from '@/lib/settleChange';

/** A refusal (4xx) is final: asking again gets the same answer. Anything else is asked up to three times more. */
const retry = (count: number, error: unknown) => !(error instanceof ApiError && error.status < 500) && count < 3;

/**
 * The pharmacy's retention period (GET /certification/pharmacies/{id}/retention-period, #418), read only while a
 * pharmacy is current, and saving it (PUT, 204 without a body, ADR 0039). After a save, refused or not, the period is
 * read again: what the page shows comes from the read alone.
 */
export function useRetentionPeriod(pharmacyId: MaybeRefOrGetter<string | undefined>) {
  const period = useGetCertificationPharmaciesIdRetentionPeriod(() => toValue(pharmacyId) ?? '', {
    query: { enabled: computed(() => toValue(pharmacyId) !== undefined), retry },
  });
  const queryClient = useQueryClient();
  const saving = usePutCertificationPharmaciesIdRetentionPeriod({
    mutation: {
      onError: reportedByTheScreen,
      onSettled: (_data, _error, { id }) =>
        queryClient.invalidateQueries({ queryKey: getGetCertificationPharmaciesIdRetentionPeriodQueryKey(id) }),
    },
  });

  /** Stores the period for the pharmacy. */
  function save(id: string, years: number): Promise<Settled<undefined>> {
    return settleChange(saving.mutateAsync({ id, data: { years } }));
  }

  return { period, save, isSaving: saving.isPending };
}
