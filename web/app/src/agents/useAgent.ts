import { randomUUID, type Message } from '@ag-ui/client';
import { onScopeDispose, ref, shallowRef } from 'vue';
import { codeMessage, errorMessage, type ErrorMessage } from '@/i18n/errorText';
import { connectAgent } from './connectAgent';

/**
 * A conversation with one agent: its messages, updated as each answer streams in, whether a run is under way, and why
 * the last run failed, as a message by its code (ADR 0007): a refusal's catalog text, else the panel's own. The agent
 * keeps the conversation, so every run sends all of it, until `restart` begins a new one. `state`, when given, is read as
 * each run starts and sent as the run's AG-UI state: what the page shows, which the agent's query reads as untrusted
 * context. Call it in a component's setup: the conversation ends with the component.
 */
export function useAgent(name: string, state?: () => unknown) {
  const agent = connectAgent(name);
  const messages = shallowRef<readonly Message[]>([]);
  const running = ref(false);
  const failure = ref<ErrorMessage>();

  const subscription = agent.subscribe({
    onMessagesChanged: ({ messages: changed }) => {
      messages.value = [...changed];
    },
    // A failure the host streams as RUN_ERROR ends the run without rejecting runAgent.
    onRunErrorEvent: ({ event }) => {
      // The event's message is the host's words, in English: only a code the catalog knows is shown, else the panel's own.
      failure.value = codeMessage(event.code, 'agents.failed');
    },
  });
  onScopeDispose(() => {
    subscription.unsubscribe();
    agent.abortRun();
  });

  async function send(text: string) {
    failure.value = undefined;
    running.value = true;
    if (state) {
      agent.setState(state());
    }
    agent.addMessage({ id: randomUUID(), role: 'user', content: text });
    try {
      await agent.runAgent();
    } catch (error) {
      failure.value = errorMessage(error, 'agents.failed');
    } finally {
      running.value = false;
    }
  }

  /**
   * Starts an empty conversation, as after one the host refused as too long. Only between runs: a run under way would
   * still report into the new conversation, so the panel offers it once the run has ended.
   */
  function restart() {
    if (running.value) {
      return;
    }
    agent.setMessages([]);
    failure.value = undefined;
  }

  return { messages, running, failure, send, restart };
}
