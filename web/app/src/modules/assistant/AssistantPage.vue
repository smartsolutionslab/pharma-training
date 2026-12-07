<script setup lang="ts">
// The module the agent panel choice brings; its screen is a conversation with its agent (docs/adr/0059).
import { useI18n } from 'vue-i18n';
import AgentPanel from '@/agents/AgentPanel.vue';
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
</script>

<template>
  <main>
    <h1 class="text-title">{{ t(titleKey) }}</h1>
    <h2 v-if="permission === 'granted'">{{ t('assistant.manage') }}</h2>
    <p v-if="permission === 'failed'" role="alert">{{ t('assistant.permissionsFailed') }}</p>
    <AgentPanel agent="assistant" :state="state" />
  </main>
</template>
