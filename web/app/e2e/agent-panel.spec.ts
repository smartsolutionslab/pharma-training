import { expect, test, type Page } from '@playwright/test';
import { signIn } from './signIn';

/** Sends a message from the panel and returns the AG-UI events the host streamed back for it. */
async function say(page: Page, message: string) {
  const answered = page.waitForResponse((response) => response.url().endsWith('/api/agents/assistant'));
  await page.getByRole('textbox', { name: 'Nachricht' }).fill(message);
  await page.getByRole('button', { name: 'Senden' }).click();
  const response = await answered;

  expect(response.status()).toBe(200);
  expect(response.headers()['content-type']).toContain('text/event-stream');
  expect(response.request().headers()['authorization']).toMatch(/^Bearer .+/);
  const stream = await response.text();
  return stream
    .split('\n')
    .filter((line) => line.startsWith('data:'))
    .map((line) => (JSON.parse(line.slice('data:'.length)) as { type: string }).type);
}

/**
 * What the search tool may answer in the e2e stack: Editorial's passages, or, as e2e.sh stands in for the chat model
 * only and Editorial cannot embed there, the module being unavailable. A refusal, a missing caller or a blank result
 * is a broken path through the edge and fails the test.
 */
function searchResult(label: string) {
  return new RegExp(`${label}(\\{"passages":|Failed: assistant\\.module-unavailable:)`);
}

// The AppHost runs with the stand-in model (e2e.sh sets model-stand-in): it calls the assistant's first tool,
// search_course_content, with the message as the question, and answers from the tool's result a word at a time.
// e2e.sh stands in for the chat model only, not for the embeddings model, so Editorial's search may not embed: the
// test accepts its passages or its being unavailable (searchResult), and checks that the panel shows the tool call,
// its question and that result, and streams an answer from it, turn after turn.
test('the assistant answers in the panel, streaming its text after its tool ran through the dispatcher, turn after turn', async ({
  page,
}) => {
  await signIn(page);

  await page.getByRole('link', { name: 'Assistent' }).click();
  await expect(page.getByRole('heading', { name: 'Assistent' })).toBeVisible();
  const messages = page.getByRole('list', { name: 'Nachrichten' });
  const toolCalls = messages.getByRole('listitem').filter({ hasText: 'search_course_content' });

  const first = await say(page, 'one two three');

  expect(first.filter((type) => type === 'TEXT_MESSAGE_CONTENT').length).toBeGreaterThan(1);
  expect(first).toContain('TOOL_CALL_RESULT');
  await expect(toolCalls.first()).toContainText('{"question":"one two three"}');
  await expect(toolCalls.first()).toContainText(searchResult('Ergebnis: '));
  await expect(messages).toContainText(searchResult('The tool said: '));

  // A second turn is a new question: the tool runs again for it rather than the first answer coming back.
  const second = await say(page, 'four five');

  expect(second.filter((type) => type === 'TEXT_MESSAGE_CONTENT').length).toBeGreaterThan(1);
  await expect(toolCalls).toHaveCount(2);
  await expect(toolCalls.nth(1)).toContainText('{"question":"four five"}');
  await expect(toolCalls.nth(1)).toContainText(searchResult('Ergebnis: '));
  await expect(messages).toContainText(searchResult('The tool said: '));
});
