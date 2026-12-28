import { render, screen, waitFor, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest';
import { axe } from 'vitest-axe';
import { setLanguage } from '@/i18n';
import AgentPanel from './AgentPanel.vue';

// The host's side of a run, as POST /agents/{name} streams it: AG-UI events, one server-sent event each. The test sends
// them a few at a time, so it can look at the panel while the answer is still arriving.
function eventStream() {
  const encoder = new TextEncoder();
  let stream: ReadableStreamDefaultController<Uint8Array> | undefined;
  const body = new ReadableStream<Uint8Array>({
    start(controller) {
      stream = controller;
    },
  });
  return {
    response: new Response(body, { headers: { 'Content-Type': 'text/event-stream' } }),
    send: (...events: object[]) => {
      events.forEach((event) => stream?.enqueue(encoder.encode(`data: ${JSON.stringify(event)}\n\n`)));
    },
    close: () => stream?.close(),
  };
}

const started = (runId: string) => ({ type: 'RUN_STARTED', threadId: 'thread-1', runId });
const finished = (runId: string) => ({ type: 'RUN_FINISHED', threadId: 'thread-1', runId });
const toolCall = (id: string, text: string, result: string) => [
  { type: 'TOOL_CALL_START', toolCallId: id, toolCallName: 'count_words', parentMessageId: `${id}-message` },
  { type: 'TOOL_CALL_ARGS', toolCallId: id, delta: JSON.stringify({ text }) },
  { type: 'TOOL_CALL_END', toolCallId: id },
  { type: 'TOOL_CALL_RESULT', messageId: `${id}-result`, toolCallId: id, content: result, role: 'tool' },
];
const text = (messageId: string, ...deltas: string[]) => [
  { type: 'TEXT_MESSAGE_START', messageId, role: 'assistant' },
  ...deltas.map((delta) => ({ type: 'TEXT_MESSAGE_CONTENT', messageId, delta })),
  { type: 'TEXT_MESSAGE_END', messageId },
];

/** A run answered with one text at once. */
function answer(runId: string, words: string) {
  const run = eventStream();
  run.send(started(runId), ...text(`${runId}-answer`, words), finished(runId));
  run.close();
  return run.response;
}

/** The host's refusal of a run, as every endpoint answers one: problem details with a title and a code. */
function refusal(status: number, code: string, title: string) {
  return new Response(JSON.stringify({ title, status, code }), {
    status,
    headers: { 'Content-Type': 'application/problem+json' },
  });
}

const tooLong = () =>
  refusal(413, 'agents.run-too-large', 'The conversation is too long for the agent; start a new one.');

const fetchMock = vi.fn<typeof fetch>();

// The signed-in user's token, as src/auth/accessToken reads it for every call to the host.
vi.mock('@/auth/accessToken', () => ({ accessToken: () => 'token-of-developer' }));

beforeEach(() => {
  vi.stubGlobal('fetch', fetchMock);
});

afterEach(() => {
  fetchMock.mockReset();
  vi.unstubAllGlobals();
});

/** What the panel posts for a run: the conversation, the page's state and the answers to the last run's interrupts. */
type SentRun = {
  threadId: string;
  messages: { role: string; content?: unknown }[];
  state?: unknown;
  resume?: unknown[];
};

/** The JSON body of the n-th request the panel sent. */
function sent(call: number): SentRun {
  const init = fetchMock.mock.calls[call]?.[1];
  return JSON.parse(String(init?.body)) as SentRun;
}

async function say(message: string) {
  await userEvent.type(screen.getByRole('textbox', { name: 'Nachricht' }), message);
  await userEvent.click(screen.getByRole('button', { name: 'Senden' }));
}

// The file's first test also pays for warming up jsdom and Vue, which under parallel load approaches the
// default 5 s.
test('the answer appears while it streams, after the tool call the agent made and its result', async () => {
  const run = eventStream();
  fetchMock.mockResolvedValueOnce(run.response);
  render(AgentPanel, { props: { agent: 'assistant' } });

  await say('one two three');
  run.send(
    started('run-1'),
    ...toolCall('call-1', 'one two three', '3'),
    ...text('answer-1', 'The ', 'tool ').slice(0, 3),
  );

  const messages = screen.getByRole('list', { name: 'Nachrichten' });
  expect(await within(messages).findByText('The tool')).toBeInTheDocument();
  expect(within(messages).getByText('one two three')).toBeInTheDocument();
  expect(within(messages).getByText('count_words').closest('li')).toHaveTextContent('Ergebnis: 3');
  expect(screen.getByRole('button', { name: 'Senden' })).toBeDisabled();
  expect(screen.getByRole('status')).toHaveTextContent('Antwortet');

  run.send(
    { type: 'TEXT_MESSAGE_CONTENT', messageId: 'answer-1', delta: 'said: ' },
    { type: 'TEXT_MESSAGE_CONTENT', messageId: 'answer-1', delta: '3' },
  );
  run.send({ type: 'TEXT_MESSAGE_END', messageId: 'answer-1' }, finished('run-1'));
  run.close();

  expect(await within(messages).findByText('The tool said: 3')).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('button', { name: 'Senden' })).toBeEnabled());
  expect(screen.getByRole('status')).toHaveTextContent('Antwort von assistant: The tool said: 3');
  expect(screen.getByRole('textbox', { name: 'Nachricht' })).toHaveValue('');
}, 20_000);

test("the run goes to the agent through /api with the signed-in user's token", async () => {
  const run = eventStream();
  fetchMock.mockResolvedValueOnce(run.response);
  render(AgentPanel, { props: { agent: 'assistant' } });

  await say('one two three');
  run.send(started('run-1'), ...text('answer-1', 'Hello'), finished('run-1'));
  run.close();

  expect(await screen.findByText('Hello')).toBeInTheDocument();
  const [url, init] = fetchMock.mock.calls[0] ?? [];
  expect(url).toBe('/api/agents/assistant');
  expect(init?.method).toBe('POST');
  expect(new Headers(init?.headers).get('Authorization')).toBe('Bearer token-of-developer');
  expect(sent(0).messages).toEqual([expect.objectContaining({ role: 'user', content: 'one two three' })]);
});

test('a second message goes with the whole conversation, and its answer follows the first', async () => {
  const first = eventStream();
  const second = eventStream();
  fetchMock.mockResolvedValueOnce(first.response).mockResolvedValueOnce(second.response);
  render(AgentPanel, { props: { agent: 'assistant' } });

  await say('one two three');
  first.send(
    started('run-1'),
    ...toolCall('call-1', 'one two three', '3'),
    ...text('answer-1', 'The tool said: 3'),
    finished('run-1'),
  );
  first.close();
  expect(await screen.findByText('The tool said: 3')).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('button', { name: 'Senden' })).toBeEnabled());

  await say('four five');
  second.send(
    started('run-2'),
    ...toolCall('call-2', 'four five', '2'),
    ...text('answer-2', 'The tool said: 2'),
    finished('run-2'),
  );
  second.close();

  expect(await screen.findByText('The tool said: 2')).toBeInTheDocument();
  const conversation = sent(1).messages;
  expect(conversation[0]).toEqual(expect.objectContaining({ role: 'user', content: 'one two three' }));
  expect(conversation).toContainEqual(expect.objectContaining({ role: 'tool', content: '3' }));
  expect(conversation.at(-1)).toEqual(expect.objectContaining({ role: 'user', content: 'four five' }));
  const items = within(screen.getByRole('list', { name: 'Nachrichten' })).getAllByRole('listitem');
  expect(items.map((item) => item.textContent)).toEqual([
    expect.stringContaining('one two three'),
    expect.stringContaining('Ergebnis: 3'),
    expect.stringContaining('The tool said: 3'),
    expect.stringContaining('four five'),
    expect.stringContaining('Ergebnis: 2'),
    expect.stringContaining('The tool said: 2'),
  ]);
});

test('a run the host refuses is shown as an alert, and the panel can send again', async () => {
  fetchMock.mockResolvedValueOnce(new Response('{"title":"Not found"}', { status: 404 }));
  render(AgentPanel, { props: { agent: 'nobody' } });

  await say('hello');

  expect(await screen.findByRole('alert')).toHaveTextContent(/.+/);
  await waitFor(() => expect(screen.getByRole('button', { name: 'Senden' })).toBeEnabled());
});

test('a caller over the run limit is told so in the catalog text of agents.limit-reached', async () => {
  fetchMock.mockResolvedValueOnce(
    refusal(429, 'agents.limit-reached', 'You have reached your limit of requests to the assistant; try again later.'),
  );
  render(AgentPanel, { props: { agent: 'assistant' } });

  await say('hello');

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Sie haben Ihr Limit für Anfragen an den Assistenten erreicht. Versuchen Sie es später erneut.',
  );
  expect(screen.getByRole('alert')).not.toHaveTextContent('try again later');
});

test('a conversation over the bound is told so, and a new conversation starts empty and can be sent', async () => {
  const run = eventStream();
  fetchMock
    .mockResolvedValueOnce(
      refusal(413, 'agents.run-too-large', 'The conversation is too long for the assistant; start a new one.'),
    )
    .mockResolvedValueOnce(run.response);
  render(AgentPanel, { props: { agent: 'assistant' } });

  await say('hello');
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Das Gespräch ist zu lang für den Assistenten. Beginnen Sie ein neues.',
  );

  await userEvent.click(screen.getByRole('button', { name: 'Neues Gespräch' }));
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  expect(screen.queryByText('hello')).not.toBeInTheDocument();
  const field = screen.getByRole('textbox');
  expect(field).toHaveValue('hello');

  await userEvent.clear(field);
  await say('four five');
  await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2));
  expect(sent(1).messages).toEqual([expect.objectContaining({ role: 'user', content: 'four five' })]);
});

// ADR 0001 (#617): without a model the host answers 503 model-not-configured, which stays so until an operator sets one.
// The panel says calmly that the assistant is unavailable, in its status region rather than as an alert, and offers no
// way to send the run again: the message field goes, and nothing is retried.
const modelNotConfigured = () => refusal(503, 'model-not-configured', 'The AI model is not configured.');

test('a host without a model is a calm notice that the assistant is unavailable, and nothing is sent again', async () => {
  fetchMock.mockResolvedValue(modelNotConfigured());
  render(AgentPanel, { props: { agent: 'assistant' } });

  await say('hello');

  await waitFor(() =>
    expect(screen.getByRole('status')).toHaveTextContent(
      'Der Assistent ist nicht verfügbar. Es ist kein Sprachmodell eingerichtet; KI-Funktionen stehen nicht zur Verfügung.',
    ),
  );
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: 'Nachricht' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Senden' })).not.toBeInTheDocument();
  expect(screen.getByRole('status')).not.toHaveTextContent('The AI model is not configured.');
  expect(fetchMock).toHaveBeenCalledTimes(1);
});

test('a run the host ends with the error event model-not-configured is the same calm notice', async () => {
  const run = eventStream();
  fetchMock.mockResolvedValueOnce(run.response);
  render(AgentPanel, { props: { agent: 'assistant' } });

  await say('hello');
  run.send(started('run-1'), {
    type: 'RUN_ERROR',
    message: 'The AI model is not configured.',
    code: 'model-not-configured',
  });
  run.close();

  await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Der Assistent ist nicht verfügbar.'));
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: 'Nachricht' })).not.toBeInTheDocument();
  expect(fetchMock).toHaveBeenCalledTimes(1);
});

test('in English the notice that the assistant is unavailable is English', async () => {
  setLanguage('en-GB', { remember: false });
  fetchMock.mockResolvedValue(modelNotConfigured());
  render(AgentPanel, { props: { agent: 'assistant' } });

  await userEvent.type(screen.getByRole('textbox', { name: 'Message' }), 'hello');
  await userEvent.click(screen.getByRole('button', { name: 'Send' }));

  await waitFor(() =>
    expect(screen.getByRole('status')).toHaveTextContent(
      'The assistant is unavailable. No language model is set up, so AI features are not available.',
    ),
  );
});

test('the panel saying the assistant is unavailable has no accessibility violations axe can find', async () => {
  fetchMock.mockResolvedValue(modelNotConfigured());
  const { container } = render(AgentPanel, { props: { agent: 'assistant' } });

  await say('hello');
  await waitFor(() => expect(screen.queryByRole('textbox', { name: 'Nachricht' })).not.toBeInTheDocument());

  expect(await axe(container)).toHaveNoViolations();
});

test('a new conversation cannot start while an answer streams, only once the run has ended', async () => {
  const run = eventStream();
  fetchMock.mockResolvedValueOnce(run.response);
  render(AgentPanel, { props: { agent: 'assistant' } });

  await say('one two three');
  run.send(started('run-1'), { type: 'TEXT_MESSAGE_START', messageId: 'answer-1', role: 'assistant' });
  await waitFor(() => expect(screen.getByRole('button', { name: 'Senden' })).toBeDisabled());
  expect(screen.getByRole('button', { name: 'Neues Gespräch' })).toBeDisabled();

  run.send({ type: 'TEXT_MESSAGE_END', messageId: 'answer-1' }, finished('run-1'));
  run.close();
  await waitFor(() => expect(screen.getByRole('button', { name: 'Neues Gespräch' })).toBeEnabled());
});

test('a completed answer is announced once in the status region, not while it streams', async () => {
  const run = eventStream();
  fetchMock.mockResolvedValueOnce(run.response);
  render(AgentPanel, { props: { agent: 'assistant' } });

  await say('one two three');
  run.send(started('run-1'), { type: 'TEXT_MESSAGE_START', messageId: 'answer-1', role: 'assistant' });
  run.send({ type: 'TEXT_MESSAGE_CONTENT', messageId: 'answer-1', delta: 'Three ' });
  expect(await screen.findByText('Three')).toBeInTheDocument();
  expect(screen.getByRole('status')).toHaveTextContent('Antwortet …');
  expect(screen.getByRole('status')).not.toHaveTextContent('Three');

  run.send({ type: 'TEXT_MESSAGE_CONTENT', messageId: 'answer-1', delta: 'words.' });
  run.send({ type: 'TEXT_MESSAGE_END', messageId: 'answer-1' }, finished('run-1'));
  run.close();

  await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Antwort von assistant: Three words.'));
  expect(screen.getByRole('status')).not.toHaveTextContent('Antwortet');
});

test('a refused message goes back to the field and out of the conversation, so the next one is answered', async () => {
  fetchMock.mockResolvedValueOnce(tooLong()).mockResolvedValueOnce(answer('run-2', 'Hello'));
  render(AgentPanel, { props: { agent: 'assistant' } });

  await say('far too long');

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Das Gespräch ist zu lang für den Assistenten. Beginnen Sie ein neues.',
  );
  const field = screen.getByRole('textbox', { name: 'Nachricht' });
  await waitFor(() => expect(field).toHaveValue('far too long'));
  expect(within(screen.getByRole('list', { name: 'Nachrichten' })).queryAllByRole('listitem')).toHaveLength(0);

  await userEvent.clear(field);
  await say('short');

  expect(await screen.findByText('Hello')).toBeInTheDocument();
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  expect(sent(1).messages).toEqual([expect.objectContaining({ role: 'user', content: 'short' })]);
});

test('New conversation empties a conversation that is too long, and the message in the field is answered in it', async () => {
  fetchMock
    .mockResolvedValueOnce(answer('run-1', 'Hello'))
    .mockResolvedValueOnce(tooLong())
    .mockResolvedValueOnce(answer('run-3', 'Hello again'));
  render(AgentPanel, { props: { agent: 'assistant' } });
  await say('one two three');
  expect(await screen.findByText('Hello')).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('button', { name: 'Senden' })).toBeEnabled());
  await say('four five');
  await screen.findByRole('alert');
  const field = screen.getByRole('textbox', { name: 'Nachricht' });
  await waitFor(() => expect(field).toHaveValue('four five'));

  await userEvent.click(screen.getByRole('button', { name: 'Neues Gespräch' }));

  await waitFor(() => expect(screen.queryByText('Hello')).not.toBeInTheDocument());
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  expect(field).toHaveValue('four five');
  await userEvent.click(screen.getByRole('button', { name: 'Senden' }));
  expect(await screen.findByText('Hello again')).toBeInTheDocument();
  expect(sent(2).messages).toEqual([expect.objectContaining({ role: 'user', content: 'four five' })]);
  expect(sent(2).threadId).not.toBe(sent(1).threadId);
});

test('what the user typed while the run was refused stays, after the message that comes back', async () => {
  let refuse: (response: Response) => void = () => undefined;
  fetchMock.mockReturnValueOnce(
    new Promise((resolve) => {
      refuse = resolve;
    }),
  );
  render(AgentPanel, { props: { agent: 'assistant' } });
  await say('far too long');
  const field = screen.getByRole('textbox', { name: 'Nachricht' });
  await waitFor(() => expect(field).toHaveValue(''));
  expect(screen.getByRole('button', { name: 'Neues Gespräch' })).toBeDisabled();
  await userEvent.type(field, 'and this');

  refuse(tooLong());

  await waitFor(() => expect(field).toHaveValue('far too long\nand this'));
});

test.each([
  ['an empty body', '', ''],
  ['a page', '<html>Bad Gateway</html>', 'text/html'],
  ['a problem without a code', '{"title":"Bad Gateway","status":502}', 'application/problem+json'],
  ['JSON that is no problem', '{"message":"Bad Gateway"}', 'application/json'],
])('a 502 with %s, from the way to the host, is told in a plain sentence', async (_, body, type) => {
  fetchMock.mockResolvedValueOnce(new Response(body, { status: 502, headers: { 'Content-Type': type } }));
  render(AgentPanel, { props: { agent: 'assistant' } });

  await say('hello');

  expect(await screen.findByRole('alert')).toHaveTextContent('Der Assistent konnte nicht antworten.');
});

test('a run the host ends with an error event is shown as an alert, and the panel can send again', async () => {
  const run = eventStream();
  fetchMock.mockResolvedValueOnce(run.response);
  render(AgentPanel, { props: { agent: 'assistant' } });

  await say('one two three');
  run.send(started('run-1'), { type: 'RUN_ERROR', message: 'The model is unavailable.' });
  run.close();

  expect(await screen.findByRole('alert')).toHaveTextContent('Der Assistent konnte nicht antworten.');
  expect(screen.getByRole('alert')).not.toHaveTextContent('The model is unavailable.');
  await waitFor(() => expect(screen.getByRole('button', { name: 'Senden' })).toBeEnabled());
});

test('a tool call whose run fails before its result is shown as interrupted, not as running', async () => {
  const first = eventStream();
  const second = eventStream();
  fetchMock.mockResolvedValueOnce(first.response).mockResolvedValueOnce(second.response);
  render(AgentPanel, { props: { agent: 'assistant' } });

  await say('one two three');
  first.send(started('run-1'), ...toolCall('call-1', 'one two three', '3').slice(0, 2));
  const messages = screen.getByRole('list', { name: 'Nachrichten' });
  await waitFor(() => expect(within(messages).getByText('count_words').closest('li')).toHaveTextContent('Läuft …'));

  first.send({ type: 'RUN_ERROR', message: 'The model is unavailable.' });
  first.close();
  await waitFor(() => expect(screen.getByRole('button', { name: 'Senden' })).toBeEnabled());
  const call = within(messages).getByText('count_words').closest('li');
  expect(call).toHaveTextContent('Abgebrochen');
  expect(call).not.toHaveTextContent('Läuft');

  // The next run does not bring the interrupted call back to life.
  await say('four five');
  second.send(started('run-2'), { type: 'TEXT_MESSAGE_START', messageId: 'answer-2', role: 'assistant' });
  await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Antwortet'));
  expect(within(messages).getByText('count_words').closest('li')).toHaveTextContent('Abgebrochen');
});

test('a panel given another agent starts a new conversation with it', async () => {
  const run = eventStream();
  fetchMock.mockResolvedValueOnce(run.response).mockResolvedValueOnce(eventStream().response);
  const { rerender } = render(AgentPanel, { props: { agent: 'assistant' } });
  await say('one two three');
  run.send(started('run-1'), ...text('answer-1', 'Hello'), finished('run-1'));
  run.close();
  expect(await screen.findByText('Hello')).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('button', { name: 'Senden' })).toBeEnabled());

  await rerender({ agent: 'planner' });
  await say('four five');
  await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2));

  expect(screen.queryByText('Hello')).not.toBeInTheDocument();
  expect(fetchMock.mock.calls[1]?.[0]).toBe('/api/agents/planner');
  expect(sent(1).messages).toEqual([expect.objectContaining({ role: 'user', content: 'four five' })]);
});

test('an empty message is not sent', async () => {
  render(AgentPanel, { props: { agent: 'assistant' } });

  await userEvent.click(screen.getByRole('button', { name: 'Senden' }));

  expect(await screen.findByRole('alert')).toHaveTextContent('Schreiben Sie zuerst eine Nachricht.');
  expect(fetchMock).not.toHaveBeenCalled();
});

test('the panel with a conversation has no accessibility violations axe can find', async () => {
  const run = eventStream();
  fetchMock.mockResolvedValueOnce(run.response);
  const { container } = render(AgentPanel, { props: { agent: 'assistant' } });

  await say('one two three');
  run.send(
    started('run-1'),
    ...toolCall('call-1', 'one two three', '3'),
    ...text('answer-1', 'The tool said: 3'),
    finished('run-1'),
  );
  run.close();
  expect(await screen.findByText('The tool said: 3')).toBeInTheDocument();

  expect(await axe(container)).toHaveNoViolations();
});

test("the panel sizes its text with the theme's type scale and lifts its field with an elevation", async () => {
  const run = eventStream();
  fetchMock.mockResolvedValueOnce(run.response);
  const { container } = render(AgentPanel, { props: { agent: 'assistant' } });

  await say('one two three');
  run.send(
    started('run-1'),
    ...toolCall('call-1', 'one two three', '3'),
    ...text('answer-1', 'Three'),
    finished('run-1'),
  );
  run.close();
  expect(await screen.findByText('Three')).toBeInTheDocument();

  // Tailwind's own sizes and shadows, which AGENTS.md replaces with text-caption/text-body and shadow-elevation-*, in
  // the panel's own markup; the shared components it uses (a data-slot of their own, like Button) are theirs.
  // The one exception is the message field's 16px below md, as the app's own Input has (ui/input): iOS Safari zooms
  // into a field whose text is smaller when it takes the focus.
  const outsideTheTheme = /(^|:)(text-(xs|sm|base|lg)|shadow-(2xs|xs|sm|md|lg|xl))$/;
  const field = screen.getByRole('textbox', { name: 'Nachricht' });
  const classes = [...container.querySelectorAll('[class]:not([data-slot])')].flatMap((element) =>
    [...element.classList].filter((name) => !(element === field && name === 'text-base')),
  );
  expect(classes.filter((name) => outsideTheTheme.test(name))).toEqual([]);
  expect(field).toHaveClass('text-base', 'md:text-body', 'shadow-elevation-1');
  expect(screen.getByText('Sie')).toHaveClass('text-caption');
});

// D22 (#616): the page around the panel says what it shows, a getter the panel reads as each run starts and posts as the
// run's AG-UI state, so a page that changes in between sends what it shows then.
test('each run posts as its state what the state getter returns as that run starts', async () => {
  const first = eventStream();
  const second = eventStream();
  fetchMock.mockResolvedValueOnce(first.response).mockResolvedValueOnce(second.response);
  let pharmacyId = '019a2b3c-4d5e-7f60-8a9b-000000000001';
  render(AgentPanel, { props: { agent: 'assistant', state: () => ({ pharmacyId }) } });

  await say('one two three');
  first.send(started('run-1'), ...text('answer-1', 'Hello'), finished('run-1'));
  first.close();
  expect(await screen.findByText('Hello')).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('button', { name: 'Senden' })).toBeEnabled());

  pharmacyId = '019a2b3c-4d5e-7f60-8a9b-000000000002';
  await say('four five');
  await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2));

  expect(sent(0).state).toEqual({ pharmacyId: '019a2b3c-4d5e-7f60-8a9b-000000000001' });
  expect(sent(1).state).toEqual({ pharmacyId: '019a2b3c-4d5e-7f60-8a9b-000000000002' });
});

// D18 and D22 (#616): a command the agent calls is not run; the host streams the call and ends the run with an AG-UI
// interrupt for it, and the panel shows the call as text and asks the user to confirm or decline it. The next run answers
// the interrupt in `resume`. These tests read the panel in English, as the spec names its texts.
describe('a call the agent asks the user to confirm', () => {
  beforeEach(() => {
    setLanguage('en-GB', { remember: false });
  });

  // What the model asked for, with a title that holds markup: the panel shows those characters, never an element.
  const assignment = {
    pharmacy: '019a2b3c-4d5e-7f60-8a9b-0c1d2e3f4a5b',
    courseTitle: 'Hygiene <b>x</b>',
    learners: ['Lena Lernt', 'Max Muster'],
    dueDate: '2027-01-31',
    recurrenceMonths: null,
  };

  /** The run's command call as the host streams it: the call, then no result, since nothing ran. */
  const commandCall = (id: string, args: string) => [
    { type: 'TOOL_CALL_START', toolCallId: id, toolCallName: 'assign_course', parentMessageId: `${id}-message` },
    { type: 'TOOL_CALL_ARGS', toolCallId: id, delta: args },
    { type: 'TOOL_CALL_END', toolCallId: id },
  ];

  /** RUN_FINISHED with AG-UI's interrupt outcome, one tool_call interrupt per call (D18 step 1). */
  const interrupted = (runId: string, ...calls: string[]) => ({
    type: 'RUN_FINISHED',
    threadId: 'thread-1',
    runId,
    outcome: {
      type: 'interrupt',
      interrupts: calls.map((call) => ({ id: `interrupt-of-${call}`, reason: 'tool_call', toolCallId: call })),
    },
  });

  async function say(message: string) {
    await userEvent.type(screen.getByRole('textbox', { name: 'Message' }), message);
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));
  }

  /** Renders the panel and has the agent ask, in its first run, to confirm assign_course with these arguments. */
  async function askedToConfirm(args = JSON.stringify(assignment), ...next: Response[]) {
    const run = eventStream();
    next.reduce(
      (mock, response) => mock.mockResolvedValueOnce(response),
      fetchMock.mockResolvedValueOnce(run.response),
    );
    const rendered = render(AgentPanel, { props: { agent: 'assistant' } });
    await say('Assign Hygiene to Lena Lernt and Max Muster by 31 January');
    run.send(started('run-1'), ...commandCall('call-1', args), interrupted('run-1', 'call-1'));
    run.close();
    return rendered;
  }

  /**
   * The confirmation's arguments as the user reads them: each term (dt) with its value (dd), the value's text, or the
   * text of each item when the value is a list.
   */
  function argumentsShown() {
    const confirmation = screen.getByRole('region', { name: 'Confirm assign_course' });
    const terms = within(confirmation).getAllByRole('term');
    const values = within(confirmation).getAllByRole('definition');
    return terms.map((term, index) => {
      const value = values[index];
      const items = value === undefined ? [] : within(value).queryAllByRole('listitem');
      return [
        term.textContent.trim(),
        items.length > 0 ? items.map((item) => item.textContent.trim()) : value?.textContent.trim(),
      ];
    });
  }

  test("a run that ends asking to confirm a call shows the call's name and each argument as text", async () => {
    await askedToConfirm();

    expect(await screen.findByRole('button', { name: 'Confirm assign_course' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Decline assign_course' })).toBeEnabled();
    const confirmation = screen.getByRole('region', { name: 'Confirm assign_course' });
    expect(within(confirmation).getByRole('heading', { level: 2, name: 'Confirm assign_course' })).toBeInTheDocument();
    expect(argumentsShown()).toEqual([
      ['pharmacy', '019a2b3c-4d5e-7f60-8a9b-0c1d2e3f4a5b'],
      ['courseTitle', 'Hygiene <b>x</b>'],
      ['learners', ['Lena Lernt', 'Max Muster']],
      ['dueDate', '2027-01-31'],
      ['recurrenceMonths', 'null'],
    ]);
    // The model's words are text: the title's markup is shown as characters, not rendered as an element.
    expect(confirmation.querySelector('b')).toBeNull();

    const call = within(screen.getByRole('list', { name: 'Messages' }))
      .getByText('assign_course')
      .closest('li');
    expect(call).toHaveTextContent(/awaiting your confirmation/i);
    expect(call).not.toHaveTextContent('Interrupted');
    expect(screen.getByRole('status')).toHaveTextContent('asks you to confirm assign_course');
  });

  // #661: a list of names is a list, since a name may hold a comma: joined, two learners would read as four.
  test('a list argument is shown as a list, one item per value', async () => {
    await askedToConfirm(JSON.stringify({ ...assignment, learners: ['Muster, Max', 'Lernt, Lena'] }));

    await screen.findByRole('button', { name: 'Confirm assign_course' });
    const learners = argumentsShown().find(([name]) => name === 'learners');
    expect(learners).toEqual(['learners', ['Muster, Max', 'Lernt, Lena']]);
    const confirmation = screen.getByRole('region', { name: 'Confirm assign_course' });
    expect(within(confirmation).getAllByRole('list')).toHaveLength(1);
  });

  // #661: a confirmation that appears takes the focus, so a keyboard or screen reader user lands on it; once it is
  // answered, the focus goes back to the message field rather than falling to the page's body.
  test('a confirmation that appears takes the focus', async () => {
    await askedToConfirm();

    const confirmation = await screen.findByRole('region', { name: 'Confirm assign_course' });
    await waitFor(() => expect(confirmation).toContainElement(document.activeElement as HTMLElement | null));
  });

  test.each(['Confirm assign_course', 'Decline assign_course'])(
    'after %s the focus goes back to the message field',
    async (button) => {
      const resumed = eventStream();
      await askedToConfirm(JSON.stringify(assignment), resumed.response);

      await userEvent.click(await screen.findByRole('button', { name: button }));
      resumed.send(started('run-2'), ...text('answer-2', 'Done.'), finished('run-2'));
      resumed.close();

      expect(await screen.findByText('Done.')).toBeInTheDocument();
      await waitFor(() =>
        expect(screen.queryByRole('region', { name: 'Confirm assign_course' })).not.toBeInTheDocument(),
      );
      expect(screen.getByRole('textbox', { name: 'Message' })).toHaveFocus();
    },
  );

  test('Confirm posts a run whose resume approves that call with its name and arguments, then shows its result and answer', async () => {
    const resumed = eventStream();
    await askedToConfirm(JSON.stringify(assignment), resumed.response);

    await userEvent.click(await screen.findByRole('button', { name: 'Confirm assign_course' }));
    resumed.send(
      started('run-2'),
      { type: 'TOOL_CALL_RESULT', messageId: 'call-1-result', toolCallId: 'call-1', content: 'Assigned', role: 'tool' },
      ...text('answer-2', 'The tool said: Assigned'),
      finished('run-2'),
    );
    resumed.close();

    expect(await screen.findByText('The tool said: Assigned')).toBeInTheDocument();
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2));
    expect(sent(1).resume).toEqual([
      {
        interruptId: 'interrupt-of-call-1',
        status: 'resolved',
        payload: {
          approved: true,
          toolCall: { callId: 'call-1', name: 'assign_course', arguments: assignment },
        },
      },
    ]);
    // A confirmation is no message of the user's: the run carries the conversation as it was, and the answer in resume.
    expect(sent(1).messages.filter((message) => message.role === 'user')).toHaveLength(1);
    const call = within(screen.getByRole('list', { name: 'Messages' }))
      .getByText('assign_course')
      .closest('li');
    expect(call).toHaveTextContent('Result: Assigned');
    await waitFor(() =>
      expect(screen.queryByRole('region', { name: 'Confirm assign_course' })).not.toBeInTheDocument(),
    );
  });

  test('Decline posts a run whose resume declines that call', async () => {
    const resumed = eventStream();
    await askedToConfirm(JSON.stringify(assignment), resumed.response);

    await screen.findByRole('button', { name: 'Confirm assign_course' });
    await userEvent.click(screen.getByRole('button', { name: 'Decline assign_course' }));
    resumed.send(
      started('run-2'),
      { type: 'TOOL_CALL_RESULT', messageId: 'call-1-result', toolCallId: 'call-1', content: 'Rejected', role: 'tool' },
      ...text('answer-2', 'The tool said: Rejected'),
      finished('run-2'),
    );
    resumed.close();

    expect(await screen.findByText('The tool said: Rejected')).toBeInTheDocument();
    expect(sent(1).resume).toEqual([
      {
        interruptId: 'interrupt-of-call-1',
        status: 'resolved',
        payload: {
          approved: false,
          toolCall: { callId: 'call-1', name: 'assign_course', arguments: assignment },
        },
      },
    ]);
    await waitFor(() =>
      expect(screen.queryByRole('region', { name: 'Confirm assign_course' })).not.toBeInTheDocument(),
    );
  });

  test('a message sent while a confirmation is pending cancels it, naming the call, and goes after the conversation', async () => {
    const next = eventStream();
    await askedToConfirm(JSON.stringify(assignment), next.response);
    await screen.findByRole('button', { name: 'Confirm assign_course' });
    await waitFor(() => expect(screen.getByRole('button', { name: 'Send' })).toBeEnabled());

    await say('Rather not.');
    next.send(started('run-2'), ...text('answer-2', 'Nothing was assigned.'), finished('run-2'));
    next.close();

    expect(await screen.findByText('Nothing was assigned.')).toBeInTheDocument();
    expect(sent(1).resume).toEqual([
      { interruptId: 'interrupt-of-call-1', status: 'cancelled', metadata: { toolCallId: 'call-1' } },
    ]);
    expect(sent(1).messages.at(-1)).toEqual(expect.objectContaining({ role: 'user', content: 'Rather not.' }));
    await waitFor(() =>
      expect(screen.queryByRole('region', { name: 'Confirm assign_course' })).not.toBeInTheDocument(),
    );
  });

  test('a new conversation forgets a pending confirmation', async () => {
    const next = eventStream();
    await askedToConfirm(JSON.stringify(assignment), next.response);
    await screen.findByRole('button', { name: 'Confirm assign_course' });
    await waitFor(() => expect(screen.getByRole('button', { name: 'New conversation' })).toBeEnabled());

    await userEvent.click(screen.getByRole('button', { name: 'New conversation' }));
    expect(screen.queryByRole('region', { name: 'Confirm assign_course' })).not.toBeInTheDocument();

    await say('Hello');
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2));
    expect(sent(1).resume ?? []).toEqual([]);
    expect(sent(1).messages).toEqual([expect.objectContaining({ role: 'user', content: 'Hello' })]);
  });

  // The page may say what an argument means: its describeArgument(tool, name, value) answers a text shown in place of the
  // raw value, or nothing to show the value as it is; blocksConfirm leaves the user Decline only. What the run posts
  // stays the call's own arguments.
  test("the page's description of an argument replaces its raw value, and Confirm still approves the call as it came", async () => {
    const describeArgument = vi.fn((tool: string, name: string, value: unknown) =>
      tool === 'assign_course' && name === 'pharmacy' && value === assignment.pharmacy
        ? { text: 'Apotheke am Markt' }
        : undefined,
    );
    const resumed = eventStream();
    const run = eventStream();
    fetchMock.mockResolvedValueOnce(run.response).mockResolvedValueOnce(resumed.response);
    render(AgentPanel, { props: { agent: 'assistant', describeArgument } });
    await say('Assign Hygiene to Lena Lernt and Max Muster by 31 January');
    run.send(started('run-1'), ...commandCall('call-1', JSON.stringify(assignment)), interrupted('run-1', 'call-1'));
    run.close();

    expect(await screen.findByRole('button', { name: 'Confirm assign_course' })).toBeEnabled();
    expect(argumentsShown()).toEqual([
      ['pharmacy', 'Apotheke am Markt'],
      ['courseTitle', 'Hygiene <b>x</b>'],
      ['learners', ['Lena Lernt', 'Max Muster']],
      ['dueDate', '2027-01-31'],
      ['recurrenceMonths', 'null'],
    ]);
    expect(screen.getByRole('region', { name: 'Confirm assign_course' })).not.toHaveTextContent(assignment.pharmacy);
    expect(describeArgument).toHaveBeenCalledWith('assign_course', 'pharmacy', assignment.pharmacy);

    await userEvent.click(screen.getByRole('button', { name: 'Confirm assign_course' }));
    resumed.send(started('run-2'), ...text('answer-2', 'Assigned.'), finished('run-2'));
    resumed.close();
    expect(await screen.findByText('Assigned.')).toBeInTheDocument();
    expect(sent(1).resume).toEqual([
      {
        interruptId: 'interrupt-of-call-1',
        status: 'resolved',
        payload: {
          approved: true,
          toolCall: { callId: 'call-1', name: 'assign_course', arguments: assignment },
        },
      },
    ]);
  });

  test('an argument the page describes as blocking Confirm shows its text and offers Decline only', async () => {
    const describeArgument = (tool: string, name: string) =>
      tool === 'assign_course' && name === 'pharmacy'
        ? { text: 'This is not the selected pharmacy.', blocksConfirm: true }
        : undefined;
    const run = eventStream();
    fetchMock.mockResolvedValueOnce(run.response);
    render(AgentPanel, { props: { agent: 'assistant', describeArgument } });
    await say('Assign Hygiene to Lena Lernt and Max Muster by 31 January');
    run.send(started('run-1'), ...commandCall('call-1', JSON.stringify(assignment)), interrupted('run-1', 'call-1'));
    run.close();

    await waitFor(() => expect(screen.getByRole('button', { name: 'Decline assign_course' })).toBeEnabled());
    expect(screen.queryByRole('button', { name: 'Confirm assign_course' })).not.toBeInTheDocument();
    expect(argumentsShown()[0]).toEqual(['pharmacy', 'This is not the selected pharmacy.']);
  });

  // #661: two pending calls of one tool are told apart by what each acts on, which the page names with actsOn (the
  // course of assign_course); each confirmation says that answering one cancels the others.
  test('several pending confirmations name their buttons after what each acts on and say answering one cancels the rest', async () => {
    const describeArgument = (tool: string, name: string, value: unknown) =>
      tool === 'assign_course' && name === 'courseTitle' && typeof value === 'string'
        ? { text: value, actsOn: true }
        : undefined;
    const run = eventStream();
    const resumed = eventStream();
    fetchMock.mockResolvedValueOnce(run.response).mockResolvedValueOnce(resumed.response);
    render(AgentPanel, { props: { agent: 'assistant', describeArgument } });
    await say('Assign Hygiene and Datenschutz to Lena Lernt');
    const privacy = { ...assignment, courseTitle: 'Datenschutz' };
    run.send(
      started('run-1'),
      ...commandCall('call-1', JSON.stringify(assignment)),
      ...commandCall('call-2', JSON.stringify(privacy)),
      interrupted('run-1', 'call-1', 'call-2'),
    );
    run.close();

    expect(await screen.findByRole('button', { name: 'Confirm assign_course: Hygiene <b>x</b>' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Decline assign_course: Hygiene <b>x</b>' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Confirm assign_course: Datenschutz' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Decline assign_course: Datenschutz' })).toBeEnabled();
    const confirmations = screen.getAllByRole('region', { name: 'Confirm assign_course' });
    expect(confirmations).toHaveLength(2);
    confirmations.forEach((confirmation) =>
      expect(confirmation).toHaveTextContent('Answering one of these confirmations cancels the others.'),
    );

    await userEvent.click(screen.getByRole('button', { name: 'Decline assign_course: Datenschutz' }));
    resumed.send(started('run-2'), ...text('answer-2', 'Nothing was assigned.'), finished('run-2'));
    resumed.close();
    expect(await screen.findByText('Nothing was assigned.')).toBeInTheDocument();
    expect(sent(1).resume).toEqual([
      { interruptId: 'interrupt-of-call-1', status: 'cancelled', metadata: { toolCallId: 'call-1' } },
      {
        interruptId: 'interrupt-of-call-2',
        status: 'resolved',
        payload: { approved: false, toolCall: { callId: 'call-2', name: 'assign_course', arguments: privacy } },
      },
    ]);
  });

  test('a single pending confirmation says nothing of others', async () => {
    await askedToConfirm();

    const confirmation = await screen.findByRole('region', { name: 'Confirm assign_course' });
    expect(confirmation).not.toHaveTextContent(/cancels the others/i);
  });

  test('a call whose arguments do not parse shows them as they came and offers Decline only', async () => {
    await askedToConfirm('{"courseTitle": "Hygiene", ');

    expect(await screen.findByRole('button', { name: 'Decline assign_course' })).toBeEnabled();
    expect(screen.queryByRole('button', { name: 'Confirm assign_course' })).not.toBeInTheDocument();
    const confirmation = screen.getByRole('region', { name: 'Confirm assign_course' });
    expect(confirmation).toHaveTextContent('{"courseTitle": "Hygiene",');
  });

  test('a resume the host refuses is shown as an alert, and the confirmation stays to be declined', async () => {
    const declined = eventStream();
    await askedToConfirm(
      JSON.stringify(assignment),
      refusal(409, 'agents.confirmation-mismatch', 'The call you confirmed is not the one the assistant asked about.'),
      declined.response,
    );

    await userEvent.click(await screen.findByRole('button', { name: 'Confirm assign_course' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'The call you confirmed is not the one the assistant asked about; nothing was sent. Decline it or start a new conversation.',
    );
    await waitFor(() => expect(screen.getByRole('button', { name: 'Decline assign_course' })).toBeEnabled());
    expect(screen.getByRole('region', { name: 'Confirm assign_course' })).toBeInTheDocument();

    // #661: the confirmation that stayed can still be declined, and the run that declines it answers the same call.
    await userEvent.click(screen.getByRole('button', { name: 'Decline assign_course' }));
    declined.send(started('run-3'), ...text('answer-3', 'Nothing was assigned.'), finished('run-3'));
    declined.close();

    expect(await screen.findByText('Nothing was assigned.')).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledTimes(3);
    expect(sent(2).resume).toEqual([
      {
        interruptId: 'interrupt-of-call-1',
        status: 'resolved',
        payload: {
          approved: false,
          toolCall: { callId: 'call-1', name: 'assign_course', arguments: assignment },
        },
      },
    ]);
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    await waitFor(() =>
      expect(screen.queryByRole('region', { name: 'Confirm assign_course' })).not.toBeInTheDocument(),
    );
  });

  test('the confirmation and the message field cannot be used while the confirmed run is under way', async () => {
    const resumed = eventStream();
    await askedToConfirm(JSON.stringify(assignment), resumed.response);

    await userEvent.click(await screen.findByRole('button', { name: 'Confirm assign_course' }));
    resumed.send(started('run-2'));

    await waitFor(() => expect(screen.getByRole('button', { name: 'Send' })).toBeDisabled());
    expect(screen.getByRole('button', { name: 'Confirm assign_course' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Decline assign_course' })).toBeDisabled();

    resumed.send(...text('answer-2', 'Done'), finished('run-2'));
    resumed.close();
    expect(await screen.findByText('Done')).toBeInTheDocument();
  });

  test('the panel with a pending confirmation has no accessibility violations axe can find', async () => {
    const { container } = await askedToConfirm();

    await screen.findByRole('button', { name: 'Confirm assign_course' });

    expect(await axe(container)).toHaveNoViolations();
  });
});
