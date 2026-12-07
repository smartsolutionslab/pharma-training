<script setup lang="ts">
// The module the agent panel choice brings; its screen is a conversation with its agent (docs/adr/0059).
import { useI18n } from 'vue-i18n';
import AgentPanel from '@/agents/AgentPanel.vue';
import type { ArgumentDescription } from '@/agents/describeArgument';
import { useCurrentPharmacy } from '@/shell/useCurrentPharmacy';
import { titleKey } from './titleKey';
import { useCanManage } from './useCanManage';

const { t } = useI18n();
const permission = useCanManage();

// The agent's pharmacy tools act in the pharmacy the user works in (useCurrentPharmacy: their only membership, or the
// one they chose among several), read as each run starts; with none current, the run carries no pharmacy (D22).
const { current } = useCurrentPharmacy();

function state() {
  return current.value === undefined ? {} : { pharmacyId: current.value.id };
}

// The model chooses assign_course's pharmacy, so its confirmation names it from the user's memberships (the same cached
// query as the pharmacy picker's): the current pharmacy by its name, any other value, or any value while none is
// current, as a warning that leaves the user Decline only. The run still resumes with the call's own arguments.
function describeArgument(tool: string, name: string, value: unknown): ArgumentDescription | undefined {
  if (tool !== 'assign_course' || name !== 'pharmacy') {
    return undefined;
  }
  const pharmacy = current.value;
  if (pharmacy === undefined || value !== pharmacy.id) {
    const shown = typeof value === 'string' ? value : JSON.stringify(value);
    return { text: t('assistant.notTheSelectedPharmacy', { pharmacy: shown }), blocksConfirm: true };
  }
  return { text: pharmacy.name };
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
