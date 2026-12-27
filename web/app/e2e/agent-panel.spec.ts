import AxeBuilder from '@axe-core/playwright';
import { expect, test, type Page } from '@playwright/test';
import { pharmacyName, registerPharmacy } from './compliance';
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
test(
  'the assistant answers in the panel, streaming its text after its tool ran through the dispatcher, turn after turn',
  { tag: ['@assistant', '@editorial'] },
  async ({ page }) => {
    await signIn(page);

    await page.getByRole('link', { name: 'Assistent' }).click();
    // Level 1: the start page shows the same panel under an h2 "KI-Assistent", and a message typed there goes with that page.
    await expect(page.getByRole('heading', { level: 1, name: 'Assistent' })).toBeVisible();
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
  },
);

/** An AG-UI event as the host streams it, with what the confirmation test reads of RUN_FINISHED. */
type AgUiEvent = { type: string; outcome?: { type: string; interrupts?: { reason: string; toolCallId?: string }[] } };

/** Does what starts a run (sending a message, confirming, declining) and returns the AG-UI events the host streamed. */
async function run(page: Page, act: () => Promise<void>) {
  const answered = page.waitForResponse((response) => response.url().endsWith('/api/agents/assistant'));
  await act();
  const response = await answered;

  expect(response.status()).toBe(200);
  const stream = await response.text();
  return stream
    .split('\n')
    .filter((line) => line.startsWith('data:'))
    .map((line) => JSON.parse(line.slice('data:'.length)) as AgUiEvent);
}

/** How the run ended: AG-UI's outcome type, `success` when RUN_FINISHED names none. */
function outcome(events: AgUiEvent[]) {
  return events.find((event) => event.type === 'RUN_FINISHED')?.outcome?.type ?? 'success';
}

/**
 * Makes the pharmacy current in the shell, read in English: chosen in the switcher when the developer belongs to several
 * (earlier runs and other specs add some), or current by itself when it is their only one, as compliance.ts's signInTo
 * does in German.
 */
async function workIn(page: Page, pharmacy: string) {
  // Exactly: the start page has regions whose names hold the word too.
  const region = page.getByRole('region', { name: 'Pharmacy', exact: true });
  const chosen = region.getByRole('button', { name: `Pharmacy: ${pharmacy}`, exact: true });
  const only = region.getByRole('paragraph').filter({ has: page.getByText(pharmacy, { exact: true }) });
  // Any switcher but this pharmacy's, by its whole name: a name that holds this one ("… Nord") is another.
  const escaped = pharmacy.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const another = region.getByRole('button', { name: new RegExp(`^(Choose a pharmacy|Pharmacy: (?!${escaped}$).+)$`) });
  await expect(chosen.or(only).or(another)).toBeVisible();
  if (await another.isVisible()) {
    await another.click();
    await page
      .getByRole('menu', { name: 'Pharmacies' })
      .getByRole('menuitemradio', { name: new RegExp(`^${escaped}`) })
      .click();
    await expect(chosen).toBeVisible();
  }
}

/** The day `days` from today, as yyyy-MM-dd. */
function inDays(days: number) {
  return new Date(Date.now() + days * 24 * 60 * 60 * 1000).toISOString().slice(0, 10);
}

// #616 T27 (D18, D22): a command the agent calls is not run until the user confirms it in the panel. The stand-in model
// calls the tool a message names with the JSON after it (StandInChatClient), so the test asks for assign_course in a
// pharmacy the developer registered through the host's API (which makes them its manager and only member) and works in:
// the confirmation names it, and only the pharmacy the user works in can be confirmed (#654 review). Declined, the
// tool's result says it was rejected and nothing else is asked; asked again and confirmed, the call goes through the
// edge, the host's check of the confirmation and the tool to Compliance, whose member list knows no one by the learner's
// name. No data is seeded, and nothing can be assigned. The panel is read in English, as the spec names the
// confirmation's texts.
test.describe('in English', () => {
  test.use({ locale: 'en-US' });

  test(
    'the assistant asks before it assigns a course: declined, nothing runs; confirmed, the call reaches Compliance',
    { tag: ['@assistant', '@compliance', '@organisation'] },
    async ({ page }) => {
      const name = pharmacyName('E2E Assistant');
      const { id: pharmacy } = await registerPharmacy(page.request, name);
      await signIn(page);
      await workIn(page, name);
      await page.getByRole('link', { name: 'Assistant' }).click();
      await expect(page.getByRole('heading', { level: 1, name: 'Assistant' })).toBeVisible();

      const dueDate = inDays(30);
      const message = `assign_course ${JSON.stringify({
        pharmacy,
        courseTitle: 'E2E course',
        learners: ['Nobody Known'],
        dueDate,
        recurrenceMonths: null,
      })}`;
      const field = page.getByRole('textbox', { name: 'Message' });
      const send = async () => {
        await field.fill(message);
        await page.getByRole('button', { name: 'Send' }).click();
      };
      const confirmation = page.getByRole('region', { name: 'Confirm assign_course' });
      // The tool calls' entries, not the user's messages, which name the tool too.
      const calls = page
        .getByRole('list', { name: 'Messages' })
        .getByRole('listitem')
        .filter({ hasText: /Tool call/ })
        .filter({ hasText: 'assign_course' });

      const asked = await run(page, send);

      expect(outcome(asked)).toBe('interrupt');
      await expect(confirmation.getByRole('heading', { level: 2, name: 'Confirm assign_course' })).toBeVisible();
      await expect(confirmation.getByRole('term')).toHaveText([
        'pharmacy',
        'courseTitle',
        'learners',
        'dueDate',
        'recurrenceMonths',
      ]);
      await expect(confirmation.getByRole('definition')).toHaveText([
        name,
        'E2E course',
        'Nobody Known',
        dueDate,
        'null',
      ]);
      await expect(calls.first()).toContainText(/awaiting your confirmation/i);
      await expect(page.getByRole('status')).toContainText('asks you to confirm assign_course');
      // The confirmation takes the focus, and gives it back to the message field once answered (#661).
      await expect(confirmation).toBeFocused();
      const results = await new AxeBuilder({ page }).include('main').analyze();
      expect(results.violations).toEqual([]);

      const declined = await run(page, () => page.getByRole('button', { name: 'Decline assign_course' }).click());

      expect(outcome(declined)).not.toBe('interrupt');
      await expect(calls.first()).toContainText(/Result: .*reject/i);
      await expect(confirmation).toHaveCount(0);
      await expect(field).toBeFocused();

      // The same request again, confirmed this time: the call runs, and Compliance's members of the pharmacy, the
      // developer alone, hold no one by the learner's name, which the tool reports as its result.
      const askedAgain = await run(page, send);

      expect(outcome(askedAgain)).toBe('interrupt');
      await expect(calls).toHaveCount(2);
      await expect(confirmation.getByRole('definition')).toHaveText([
        name,
        'E2E course',
        'Nobody Known',
        dueDate,
        'null',
      ]);

      const confirmed = await run(page, () => page.getByRole('button', { name: 'Confirm assign_course' }).click());

      expect(outcome(confirmed)).not.toBe('interrupt');
      await expect(calls.nth(1)).toContainText('Result: Failed: assistant.learner-not-found:');
      await expect(page.getByRole('list', { name: 'Messages' })).toContainText(
        'The tool said: Failed: assistant.learner-not-found:',
      );
      await expect(confirmation).toHaveCount(0);
    },
  );
});
