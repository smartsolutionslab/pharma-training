<script setup lang="ts">
// The module the agent panel choice brings; its screen is a conversation with its agent (docs/adr/0059). The start page
// shows the same panel (#617).
import { useI18n } from 'vue-i18n';
import AgentPanel from '@/agents/AgentPanel.vue';
import { titleKey } from './titleKey';
import { useAssistantContext } from './useAssistantContext';

const { t } = useI18n();
const { state, describeArgument } = useAssistantContext();
</script>

<template>
  <main>
    <h1 class="text-title">{{ t(titleKey) }}</h1>
    <AgentPanel agent="assistant" :state="state" :describe-argument="describeArgument" />
  </main>
</template>
