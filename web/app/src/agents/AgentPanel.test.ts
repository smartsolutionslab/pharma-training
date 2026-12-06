import { render, screen, waitFor, within } from '@testing-library/vue';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { axe } from 'vitest-axe';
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

/** The JSON body of the n-th request the panel sent. */
function sent(call: number): { messages: { role: string; content?: unknown }[] } {
  const init = fetchMock.mock.calls[call]?.[1];
  return JSON.parse(String(init?.body)) as { messages: { role: string; content?: unknown }[] };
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

const problem = (status: number, code: string, title: string) =>
  new Response(JSON.stringify({ status, title, code }), {
    status,
    headers: { 'Content-Type': 'application/problem+json' },
  });

test('a caller over the run limit is told so in the catalog text of agents.limit-reached', async () => {
  fetchMock.mockResolvedValueOnce(
    problem(429, 'agents.limit-reached', 'You have reached your limit of requests to the assistant; try again later.'),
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
      problem(413, 'agents.run-too-large', 'The conversation is too long for the assistant; start a new one.'),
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

  await say('four five');
  await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2));
  expect(sent(1).messages).toEqual([expect.objectContaining({ role: 'user', content: 'four five' })]);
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
