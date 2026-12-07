import { useI18n } from 'vue-i18n';
import type { ArgumentDescription } from '@/agents/describeArgument';
import { useCurrentPharmacy } from '@/shell/useCurrentPharmacy';

/**
 * What a page gives the assistant's panel about where the user works, on the assistant's page and on the start page
 * (#617): `state`, the run's AG-UI state, and `describeArgument`, how a call to confirm names its pharmacy.
 *
 * The agent's pharmacy tools act in the pharmacy the user works in (useCurrentPharmacy: their only membership, or the
 * one they chose among several), read as each run starts; with none current, the run carries no pharmacy (D22).
 *
 * The model chooses assign_course's pharmacy, so its confirmation names it from the user's memberships (the same cached
 * query as the pharmacy picker's): the current pharmacy by its name, any other value, or any value while none is
 * current, as a warning that leaves the user Decline only. Its course title is what the call acts on, so the buttons of
 * several pending calls name their course (#661). The run still resumes with the call's own arguments.
 */
export function useAssistantContext() {
  const { t } = useI18n();
  const { current } = useCurrentPharmacy();

  function state() {
    return current.value === undefined ? {} : { pharmacyId: current.value.id };
  }

  function describeArgument(tool: string, name: string, value: unknown): ArgumentDescription | undefined {
    if (tool !== 'assign_course') {
      return undefined;
    }
    if (name === 'courseTitle') {
      return typeof value === 'string' && value.trim() !== '' ? { text: value, actsOn: true } : undefined;
    }
    if (name !== 'pharmacy') {
      return undefined;
    }
    const pharmacy = current.value;
    if (pharmacy === undefined || value !== pharmacy.id) {
      const shown = typeof value === 'string' ? value : JSON.stringify(value);
      return { text: t('assistant.notTheSelectedPharmacy', { pharmacy: shown }), blocksConfirm: true };
    }
    return { text: pharmacy.name };
  }

  return { state, describeArgument };
}
