<script setup lang="ts">
// The module the agent panel choice brings; its screen is a conversation with its agent (docs/adr/0059). The start page
// shows the same panel (#617).
import { useI18n } from 'vue-i18n';
import AgentPanel from '@/agents/AgentPanel.vue';
import { titleKey } from './titleKey';
import { useAssistantContext } from './useAssistantContext';
import { useCanManage } from './useCanManage';

const { t } = useI18n();
const permission = useCanManage();
const { state, describeArgument } = useAssistantContext();
</script>

<template>
  <main>
    <h1 class="text-title">{{ t(titleKey) }}</h1>
    <h2 v-if="permission === 'granted'">{{ t('assistant.manage') }}</h2>
    <p v-if="permission === 'failed'" role="alert">{{ t('assistant.permissionsFailed') }}</p>
    <AgentPanel agent="assistant" :state="state" :describe-argument="describeArgument" />
  </main>
</template>
