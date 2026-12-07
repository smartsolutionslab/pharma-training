<script setup lang="ts">
import type { DescribeArgument } from './describeArgument';
import AgentConversation from './AgentConversation.vue';

/**
 * A conversation with one of the host's agents, over AG-UI (POST /api/agents/{name}): the user's messages, each tool
 * call the agent makes with its result, and the agent's answers while they stream in. Another agent starts another
 * conversation. A command the agent calls waits for the user to confirm or decline it (D18, D22).
 */
const { agent, state, describeArgument } = defineProps<{
  agent: string;
  /** What the page shows, read as each run starts and posted as the run's AG-UI state (untrusted to the agent). */
  state?: () => unknown;
  /** What an argument of a call to confirm means to the page, shown in place of its raw value (see DescribeArgument). */
  describeArgument?: DescribeArgument;
}>();
</script>

<template>
  <AgentConversation :key="agent" :agent="agent" :state="state" :describe-argument="describeArgument" />
</template>
