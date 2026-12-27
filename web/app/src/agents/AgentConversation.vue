<script setup lang="ts">
import { contentToText } from '@ag-ui/client';
import { useForm } from 'vee-validate';
import { computed, nextTick, ref, useId, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { z } from 'zod';
import { Button } from '@/components/ui/button';
import { toTypedSchema } from '@/forms/toTypedSchema';
import type { MessageKey } from '@/i18n';
import { messageText } from '@/i18n/errorText';
import type { DescribeArgument } from './describeArgument';
import { putBack, useAgent, type Confirmation } from './useAgent';

/** What the panel shows of one message: the user's text, or the agent's text and tool calls; tool results go with their calls. */
type Entry =
  | { kind: 'user'; key: string; text: string }
  | { kind: 'answer'; key: string; text: string }
  | { kind: 'tool-call'; key: string; name: string; arguments: string; state: ToolCallState };

/**
 * A tool call has its result, or waits for it while its run is under way, or for the user to confirm it, or never got
 * one because its run ended.
 */
type ToolCallState =
  { kind: 'result'; result: string } | { kind: 'running' } | { kind: 'confirming' } | { kind: 'interrupted' };

const { agent, state, describeArgument } = defineProps<{
  agent: string;
  state?: () => unknown;
  describeArgument?: DescribeArgument;
}>();
const { t } = useI18n();

const messageSchema = z.object({
  message: z
    .string()
    .trim()
    .min(1, { error: 'agents.messageRequired' satisfies MessageKey }),
});

const { messages, confirmations, running, failure, unavailable, send, confirm, decline, restart } = useAgent(
  agent,
  state,
);
const { defineField, errors, handleSubmit, resetForm } = useForm({
  validationSchema: toTypedSchema(messageSchema),
  initialValues: { message: '' },
});
// The field is checked as the user types and when they send, not when it loses the focus: the panel moves the focus
// through it after a confirmation is answered, and an untouched field left that way is no mistake of the user's (#661).
const [message, messageAttributes] = defineField('message', { validateOnBlur: false });
const field = useId();
const conversation = useTemplateRef<HTMLElement>('conversation');
const messageField = useTemplateRef<HTMLTextAreaElement>('messageField');

// A screen reader hears each answer once, when its run has ended: the status region says "Answering…" while the answer
// streams, then the whole answer, never each streamed piece. A run that failed is announced by its alert instead.
const announcement = ref('');
watch(running, (now, before) => {
  if (now) {
    announcement.value = '';
    return;
  }
  // A run that ends asking for a confirmation says so, and the first confirmation takes the focus, so the keyboard and
  // a screen reader are where the answer is given (#661).
  const asked = confirmations.value[0];
  if (before && asked) {
    announcement.value = t('agents.confirmationAsked', { tool: asked.name });
    void nextTick(() => conversation.value?.querySelector<HTMLElement>('[data-confirmation]')?.focus());
    return;
  }
  const answer = entries.value.findLast((entry) => entry.kind === 'answer');
  if (before && !failure.value && answer?.kind === 'answer') {
    announcement.value = t('agents.answered', { agent, answer: answer.text });
  }
});

const submit = handleSubmit(async (values) => {
  resetForm();
  if (!(await send(values.message))) {
    message.value = putBack(values.message, message.value);
  }
});

/**
 * Answers a confirmation, Confirm or Decline. Its section goes once the run ends, so the focus goes back to the message
 * field rather than falling to the page's body; a run that asks again, or a resume the host refuses, which keeps the
 * confirmation, brings it back to the confirmation when the run ends.
 */
async function answer(reply: (toolCallId: string) => Promise<void>, toolCallId: string) {
  messageField.value?.focus();
  await reply(toolCallId);
}

const confirming = computed(() => new Set(confirmations.value.map((each) => each.toolCallId)));

/** An argument's value as text: a string as it is, anything else as JSON. */
function shown(value: unknown): string {
  if (typeof value === 'string') {
    return value;
  }
  return JSON.stringify(value) ?? String(value);
}

/** An argument as the page describes it, or its value as text when the page says nothing of it. */
function described(tool: string, name: string, value: unknown) {
  return describeArgument?.(tool, name, value) ?? { text: shown(value), blocksConfirm: false };
}

/**
 * The items of an argument the page says nothing of and that is a list of strings, shown one per list item, since a
 * value may hold a comma ("Muster, Max"); undefined for any other argument.
 */
function listed(tool: string, name: string, value: unknown): string[] | undefined {
  if (describeArgument?.(tool, name, value) !== undefined) {
    return undefined;
  }
  return Array.isArray(value) && value.length > 0 && value.every((each) => typeof each === 'string')
    ? value
    : undefined;
}

/** What the page names as the call's subject (see ArgumentDescription.actsOn), or undefined when it names none. */
function subject(tool: string, args: Record<string, unknown> | undefined) {
  return Object.entries(args ?? {})
    .map(([name, value]) => described(tool, name, value))
    .find((description) => description.actsOn === true)?.text;
}

/** The text of a confirmation's Confirm or Decline: the tool, and what the call acts on where the page names it. */
function answerText(answering: 'confirm' | 'decline', confirmation: Confirmation) {
  const on = subject(confirmation.name, confirmation.arguments);
  if (on === undefined) {
    return t(`agents.${answering}`, { tool: confirmation.name });
  }
  return t(`agents.${answering}On`, { tool: confirmation.name, subject: on });
}

/**
 * What each confirmation says first: nothing happens until the user confirms and, with several pending, that answering
 * one cancels the others, since an answer goes with the run's other interrupts cancelled (useAgent).
 */
const intro = computed(() =>
  confirmations.value.length > 1
    ? `${t('agents.confirmCancelsOthers')} ${t('agents.confirmIntro')}`
    : t('agents.confirmIntro'),
);

/** Whether the page leaves the user Decline only for one of the call's arguments. */
function blocked(tool: string, args: Record<string, unknown>) {
  return Object.entries(args).some(([name, value]) => described(tool, name, value).blocksConfirm === true);
}

const entries = computed(() => {
  const results = new Map(
    messages.value.flatMap((each) =>
      each.role === 'tool' ? [[each.toolCallId, contentToText(each.content)] as const] : [],
    ),
  );

  // Only a call of the run under way, after the last message the user sent, may still get its result.
  const current = messages.value.findLastIndex((each) => each.role === 'user');
  const stateOf = (id: string, index: number): ToolCallState => {
    const result = results.get(id);
    if (result !== undefined) {
      return { kind: 'result', result };
    }
    if (confirming.value.has(id)) {
      return { kind: 'confirming' };
    }
    return running.value && index > current ? { kind: 'running' } : { kind: 'interrupted' };
  };

  return messages.value.flatMap((each, index): Entry[] => {
    if (each.role === 'user') {
      return [{ kind: 'user', key: each.id, text: contentToText(each.content) }];
    }

    if (each.role !== 'assistant') {
      return [];
    }

    const text = contentToText(each.content);
    return [
      ...(text ? [{ kind: 'answer', key: each.id, text } as const] : []),
      ...(each.toolCalls ?? []).map((call) => ({
        kind: 'tool-call' as const,
        key: call.id,
        name: call.function.name,
        arguments: call.function.arguments,
        state: stateOf(call.id, index),
      })),
    ];
  });
});
</script>

<template>
  <section
    ref="conversation"
    :aria-label="t('agents.conversation', { agent })"
    class="flex max-w-3xl flex-col gap-4 p-4"
  >
    <ol :aria-label="t('agents.messages')" class="flex flex-col gap-3">
      <template v-for="entry in entries" :key="entry.key">
        <li v-if="entry.kind === 'user'" class="self-end rounded-md bg-primary px-3 py-2 text-primary-foreground">
          <p class="text-caption font-medium">{{ t('agents.you') }}</p>
          <p class="whitespace-pre-wrap">{{ entry.text }}</p>
        </li>
        <li v-else-if="entry.kind === 'answer'" class="rounded-md bg-muted px-3 py-2">
          <p class="text-caption font-medium">{{ agent }}</p>
          <p class="whitespace-pre-wrap">{{ entry.text }}</p>
        </li>
        <li v-else class="rounded-md border px-3 py-2 text-body">
          <p class="text-caption font-medium text-muted-foreground">{{ t('agents.toolCall') }}</p>
          <p>
            <code>{{ entry.name }}</code> <code class="break-all">{{ entry.arguments }}</code>
          </p>
          <p v-if="entry.state.kind === 'running'">{{ t('agents.running') }}</p>
          <p v-else-if="entry.state.kind === 'confirming'">{{ t('agents.confirming') }}</p>
          <p v-else-if="entry.state.kind === 'interrupted'">{{ t('agents.interrupted') }}</p>
          <i18n-t v-else keypath="agents.result" tag="p" scope="global">
            <template #result>
              <code>{{ entry.state.result }}</code>
            </template>
          </i18n-t>
        </li>
      </template>
    </ol>
    <section
      v-for="confirmation in confirmations"
      :key="confirmation.toolCallId"
      :aria-labelledby="`${field}-confirm-${confirmation.toolCallId}`"
      data-confirmation
      tabindex="-1"
      class="flex flex-col gap-3 rounded-md border bg-card outline-none focus-visible:ring-[3px] focus-visible:ring-ring p-4 text-card-foreground shadow-elevation-1"
    >
      <h2 :id="`${field}-confirm-${confirmation.toolCallId}`" class="text-body font-medium">
        {{ t('agents.confirmTitle', { tool: confirmation.name }) }}
      </h2>
      <p class="text-body text-muted-foreground">{{ intro }}</p>
      <dl v-if="confirmation.arguments" class="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-body">
        <template v-for="(value, key) in confirmation.arguments" :key="key">
          <dt class="font-medium">
            <code>{{ key }}</code>
          </dt>
          <dd class="break-words whitespace-pre-wrap">
            <ul v-if="listed(confirmation.name, key, value)" class="list-inside list-disc">
              <li v-for="(item, index) in listed(confirmation.name, key, value)" :key="index">{{ item }}</li>
            </ul>
            <template v-else>{{ described(confirmation.name, key, value).text }}</template>
          </dd>
        </template>
      </dl>
      <pre v-else class="text-body break-all whitespace-pre-wrap"><code>{{ confirmation.raw }}</code></pre>
      <div class="flex justify-end gap-2">
        <Button type="button" variant="outline" :disabled="running" @click="answer(decline, confirmation.toolCallId)">{{
          answerText('decline', confirmation)
        }}</Button>
        <Button
          v-if="confirmation.arguments && !blocked(confirmation.name, confirmation.arguments)"
          type="button"
          :disabled="running"
          @click="answer(confirm, confirmation.toolCallId)"
          >{{ answerText('confirm', confirmation) }}</Button
        >
      </div>
    </section>
    <!-- Without a model the conversation is unavailable: said calmly in the status region, not as an alert, and the field
         goes, since sending again would only be refused again (ADR 0001). -->
    <p role="status" class="text-body text-muted-foreground">
      <template v-if="running">{{ t('agents.answering') }}</template>
      <template v-else-if="unavailable">{{ t('agents.unavailable') }} {{ messageText(unavailable) }}</template>
      <span v-else class="sr-only">{{ announcement }}</span>
    </p>
    <p v-if="failure" role="alert" class="text-body text-destructive">{{ messageText(failure) }}</p>
    <form v-if="!unavailable" novalidate class="flex flex-col gap-2" @submit="submit">
      <label :for="field" class="text-body font-medium">{{ t('agents.message') }}</label>
      <textarea
        :id="field"
        ref="messageField"
        v-model="message"
        v-bind="messageAttributes"
        rows="3"
        :aria-invalid="errors.message ? true : undefined"
        :aria-describedby="errors.message ? `${field}-error` : undefined"
        class="flex field-sizing-content min-h-16 w-full rounded-md border border-input bg-transparent px-3 py-2 text-base md:text-body shadow-elevation-1 motion-safe:transition-[color,box-shadow] outline-none placeholder:text-muted-foreground focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring disabled:cursor-not-allowed disabled:opacity-50 aria-invalid:border-destructive aria-invalid:ring-destructive dark:bg-input/30"
      />
      <p v-if="errors.message" :id="`${field}-error`" role="alert" class="text-body text-destructive">
        {{ t(errors.message) }}
      </p>
      <div class="flex justify-end gap-2">
        <Button type="button" variant="outline" :disabled="running" @click="restart">{{
          t('agents.newConversation')
        }}</Button>
        <Button type="submit" :disabled="running">{{ t('agents.send') }}</Button>
      </div>
    </form>
  </section>
</template>
