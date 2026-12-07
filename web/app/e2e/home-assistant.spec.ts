import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { pharmacyName, registerPharmacy, signInTo } from './compliance';

// The start page's main element is the AI assistant (#617), against the AppHost with no route mocked. e2e.sh runs the
// host with the stand-in model (model-stand-in): it calls the assistant's first tool, search_course_content, with the
// message as the question, and answers "The tool said: <result>" a word at a time. e2e.sh stands in for the chat model
// only, so Editorial's search may not embed: the answer holds its passages or its being unavailable.
// The developer registers a pharmacy through the host's API and works in it; the run carries it as its state.

test('the developer asks the assistant on the start page and reads its answer as text, in the pharmacy they work in', async ({
  page,
}) => {
  const name = pharmacyName('Startseite Assistent');
  const pharmacy = await registerPharmacy(page.request, name);
  await signInTo(page, name);
  await page.goto('/');

  const assistant = page.getByRole('region', { name: 'KI-Assistent' });
  await expect(assistant.getByRole('heading', { level: 2, name: 'KI-Assistent' })).toBeVisible();
  // Above the role blocks: the start page's main element.
  const team = page.getByRole('region', { name: 'Ihr Team' });
  await expect(team).toBeVisible();
  const [assistantBox, teamBox] = await Promise.all([assistant.boundingBox(), team.boundingBox()]);
  expect(assistantBox?.y ?? Infinity).toBeLessThan(teamBox?.y ?? 0);

  const answered = page.waitForResponse((response) => response.url().endsWith('/api/agents/assistant'));
  await assistant.getByRole('textbox', { name: 'Nachricht' }).fill('one two three');
  await assistant.getByRole('button', { name: 'Senden' }).click();
  const response = await answered;

  expect(response.status()).toBe(200);
  expect((response.request().postDataJSON() as { state?: unknown }).state).toEqual({ pharmacyId: pharmacy.id });
  // The whole stream, as agent-panel.spec.ts reads it: the search tool may wait on Editorial longer than an assertion.
  expect(await response.text()).toContain('RUN_FINISHED');
  const messages = assistant.getByRole('list', { name: 'Nachrichten' });
  await expect(messages).toContainText(/The tool said: (\{"passages":|Failed: assistant\.module-unavailable:)/);
  await expect(assistant.getByRole('status')).toContainText('Antwort von assistant: The tool said:');
  await expect(assistant.getByRole('button', { name: 'Senden' })).toBeEnabled();

  const results = await new AxeBuilder({ page }).include('main').analyze();
  expect(results.violations).toEqual([]);
});
