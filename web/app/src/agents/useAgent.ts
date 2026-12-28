import { buildResumeArray, randomUUID, type Interrupt, type Message, type ResumeEntry } from '@ag-ui/client';
import { onScopeDispose, ref, shallowRef } from 'vue';
import { z } from 'zod';
import { ApiError } from '@/api/baseApi';
import { codeMessage, errorMessage, type ErrorMessage } from '@/i18n/errorText';
import { connectAgent, startThread } from './connectAgent';

/**
 * A call the agent asked the user to confirm (D18, D22): the interrupt the run ended with, joined with the tool call it
 * names. `arguments` is the call's JSON object, or undefined when it does not parse, and `raw` the text as it came.
 */
export interface Confirmation {
  interruptId: string;
  toolCallId: string;
  name: string;
  arguments: Record<string, unknown> | undefined;
  raw: string;
}

/**
 * The host's answer when no model is configured (ADR 0001): it stays so until an operator sets one, so the conversation
 * is unavailable rather than failed, and nothing sends it again.
 */
const modelNotConfigured = 'model-not-configured';

/** The answers to a run's interrupts, by interrupt id. */
type Responses = Parameters<typeof buildResumeArray>[1];

/** The model's arguments are untrusted input: only a JSON object counts as arguments. */
const argumentsSchema = z.record(z.string(), z.unknown());

function parseArguments(raw: string): Record<string, unknown> | undefined {
  try {
    const parsed = argumentsSchema.safeParse(JSON.parse(raw));
    return parsed.success ? parsed.data : undefined;
  } catch {
    return undefined;
  }
}

/** The pending interrupts of reason tool_call that name a call in the conversation, with that call. */
function confirmationsOf(interrupts: readonly Interrupt[], messages: readonly Message[]): Confirmation[] {
  const calls = new Map(
    messages.flatMap((message) =>
      message.role === 'assistant' ? (message.toolCalls ?? []).map((call) => [call.id, call] as const) : [],
    ),
  );
  return interrupts.flatMap((interrupt) => {
    const call =
      interrupt.reason === 'tool_call' && interrupt.toolCallId !== undefined
        ? calls.get(interrupt.toolCallId)
        : undefined;
    if (!call) {
      return [];
    }
    const raw = call.function.arguments;
    return [
      { interruptId: interrupt.id, toolCallId: call.id, name: call.function.name, arguments: parseArguments(raw), raw },
    ];
  });
}

/** Every interrupt cancelled, naming its call where it has one, as a message the user sends meanwhile answers them. */
function cancelled(interrupts: readonly Interrupt[]): Responses {
  return Object.fromEntries(
    interrupts.map((interrupt) => [
      interrupt.id,
      {
        status: 'cancelled' as const,
        ...(interrupt.toolCallId !== undefined ? { metadata: { toolCallId: interrupt.toolCallId } } : {}),
      },
    ]),
  );
}

/**
 * A conversation with one agent: its messages, updated as each answer streams in, whether a run is under way, and why
 * the last run failed, as a message by its code (ADR 0007): a refusal's catalog text, else the panel's own. The agent
 * keeps the conversation, so every run sends all of it, until `restart` begins a new one. `state`, when given, is read as
 * each run starts and sent as the run's AG-UI state: what the page shows, which the agent's query reads as untrusted
 * context. A run that ends asking to confirm a call leaves it in `confirmations` until the user confirms or declines it,
 * sends another message, which cancels it, or starts over, which forgets it (D18, D22). A host without a model
 * (model-not-configured, as a refusal or an error event) leaves the conversation `unavailable`, with the catalog's text
 * for it, and takes no further run. `send` answers false when the host refused the run before anything came back; the
 * message is then out of the conversation again, or every later run would be refused for it too. Call it in a component's
 * setup: the conversation ends with the component.
 */
export function useAgent(name: string, state?: () => unknown) {
  const agent = connectAgent(name);
  const messages = shallowRef<readonly Message[]>([]);
  const confirmations = shallowRef<readonly Confirmation[]>([]);
  const running = ref(false);
  const failure = ref<ErrorMessage>();
  const unavailable = ref<ErrorMessage>();
  let runFailed = false;

  const withoutModel = () => {
    unavailable.value = codeMessage(modelNotConfigured, 'agents.failed');
  };

  const subscription = agent.subscribe({
    onMessagesChanged: ({ messages: changed }) => {
      messages.value = [...changed];
    },
    // A failure the host streams as RUN_ERROR ends the run without rejecting runAgent.
    onRunErrorEvent: ({ event }) => {
      runFailed = true;
      if (event.code === modelNotConfigured) {
        withoutModel();
        return;
      }
      // The event's message is the host's words, in English: only a code the catalog knows is shown, else the panel's own.
      failure.value = codeMessage(event.code, 'agents.failed');
    },
  });
  onScopeDispose(() => {
    subscription.unsubscribe();
    agent.abortRun();
  });

  /**
   * Runs the agent with the conversation as it is and, after a run that ended in interrupts, their answers in `resume`.
   * A run the host refuses changes nothing, so a confirmation it answered stays to be answered again; it answers false
   * then, and true otherwise.
   */
  async function run(resume?: ResumeEntry[]) {
    if (unavailable.value) {
      return true;
    }
    failure.value = undefined;
    runFailed = false;
    running.value = true;
    if (state) {
      agent.setState(state());
    }
    try {
      await agent.runAgent(resume ? { resume } : undefined);
      if (runFailed) {
        // The run ended without an outcome: nothing is left to confirm, and the host answers an open call as interrupted.
        agent.pendingInterrupts = [];
      }
      confirmations.value = confirmationsOf(agent.pendingInterrupts, agent.messages);
      if (confirmations.value.length < agent.pendingInterrupts.length) {
        // An interrupt the panel cannot ask about: shown as a failure, and cancelled with the next message.
        failure.value = codeMessage(undefined, 'agents.failed');
      }
      return true;
    } catch (error) {
      if (error instanceof ApiError && error.failureCode === modelNotConfigured) {
        withoutModel();
        return true;
      }
      failure.value = errorMessage(error, 'agents.failed');
      return false;
    } finally {
      running.value = false;
    }
  }

  async function send(text: string) {
    if (unavailable.value) {
      return true;
    }
    const pending = agent.pendingInterrupts;
    const id = randomUUID();
    agent.addMessage({ id, role: 'user', content: text });
    const ended = await run(pending.length > 0 ? buildResumeArray(pending, cancelled(pending)) : undefined);
    if (ended || agent.messages.at(-1)?.id !== id) {
      return true;
    }
    agent.setMessages(agent.messages.slice(0, -1));
    return false;
  }

  /** Answers the confirmation of one call, approved or not, and cancels any other interrupt the run ended with. */
  async function answer(toolCallId: string, approved: boolean) {
    const confirmation = confirmations.value.find((each) => each.toolCallId === toolCallId);
    if (running.value || !confirmation) {
      return;
    }
    if (confirmation.arguments === undefined && approved) {
      // Arguments that do not parse cannot be shown, so they cannot be confirmed.
      return;
    }
    const pending = agent.pendingInterrupts;
    const responses = cancelled(pending);
    // Arguments that do not parse cannot be named in an approval: declining them cancels the call instead.
    if (confirmation.arguments !== undefined) {
      responses[confirmation.interruptId] = {
        status: 'resolved',
        payload: {
          approved,
          toolCall: { callId: confirmation.toolCallId, name: confirmation.name, arguments: confirmation.arguments },
        },
      };
    }
    await run(buildResumeArray(pending, responses));
  }

  const confirm = (toolCallId: string) => answer(toolCallId, true);
  const decline = (toolCallId: string) => answer(toolCallId, false);

  /**
   * Starts an empty conversation, as after one the host refused as too long, and forgets any pending confirmation: no
   * run answers it. Only between runs: a run under way would still report into the new conversation, so the panel
   * offers it once the run has ended.
   */
  function restart() {
    if (running.value) {
      return;
    }
    startThread(agent);
    agent.pendingInterrupts = [];
    confirmations.value = [];
    failure.value = undefined;
  }

  return { messages, confirmations, running, failure, unavailable, send, confirm, decline, restart };
}

/** The message that comes back to the field, before what the user typed there while it was on its way. */
export function putBack(message: string, typed: string) {
  return typed ? `${message}\n${typed}` : message;
}
