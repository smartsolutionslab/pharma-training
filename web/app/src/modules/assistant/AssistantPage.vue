<script setup lang="ts">
// The module the agent panel choice brings; its screen is a conversation with its agent (docs/adr).
import AgentPanel from '@/agents/AgentPanel.vue';
import { useCanManage } from './useCanManage';

const permission = useCanManage();
</script>

<template>
  <main>
    <h1>Assistant</h1>
    <h2 v-if="permission === 'granted'">Manage</h2>
    <p v-if="permission === 'failed'" role="alert">Permissions for assistant could not be loaded.</p>
    <AgentPanel agent="assistant" />
  </main>
</template>
