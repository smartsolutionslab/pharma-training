<script setup lang="ts">
// The module the agent panel choice brings; its screen is a conversation with its agent (docs/adr/0059).
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';
import AgentPanel from '@/agents/AgentPanel.vue';
import type { ArgumentDescription } from '@/agents/describeArgument';
import { useGetOrganisationPharmaciesMine } from '@/api/generated';
import { myPharmaciesParams } from '@/shell/useMyPharmacies';
import { useSelectedPharmacyStore } from '@/stores/selectedPharmacy';
import { titleKey } from './titleKey';
import { useCanManage } from './useCanManage';

const { t } = useI18n();
const permission = useCanManage();

// The agent's pharmacy tools act in the pharmacy the user selected, read from the store as each run starts (the app's
// Pinia is active by then); with none selected, the run carries no pharmacy (D22).
function state() {
  const { pharmacyId } = useSelectedPharmacyStore();
  return pharmacyId === null ? {} : { pharmacyId };
}

// The model chooses assign_course's pharmacy, so its confirmation names it from the user's memberships, read only once
// a confirmation asks for them (the same cached query as the pharmacy picker's): the selected pharmacy by its name, any
// other value as a warning that leaves the user Decline only. The run still resumes with the call's own arguments.
const membershipsWanted = ref(false);
const memberships = useGetOrganisationPharmaciesMine(myPharmaciesParams, { query: { enabled: membershipsWanted } });

function describeArgument(tool: string, name: string, value: unknown): ArgumentDescription | undefined {
  if (tool !== 'assign_course' || name !== 'pharmacy') {
    return undefined;
  }
  membershipsWanted.value = true;
  const { pharmacyId } = useSelectedPharmacyStore();
  const known = memberships.data.value?.items.find((membership) => membership.id === value);
  if (pharmacyId === null || value !== pharmacyId) {
    const pharmacy = known?.name ?? (typeof value === 'string' ? value : JSON.stringify(value));
    return { text: t('assistant.notTheSelectedPharmacy', { pharmacy }), blocksConfirm: true };
  }
  return known === undefined ? undefined : { text: known.name };
}
</script>

<template>
  <main>
    <h1 class="text-title">{{ t(titleKey) }}</h1>
    <h2 v-if="permission === 'granted'">{{ t('assistant.manage') }}</h2>
    <p v-if="permission === 'failed'" role="alert">{{ t('assistant.permissionsFailed') }}</p>
    <AgentPanel agent="assistant" :state="state" :describe-argument="describeArgument" />
  </main>
</template>
