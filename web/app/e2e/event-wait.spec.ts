import { expect, test } from '@playwright/test';
import { eventWait, untilEventsArrive } from './eventWait';

/**
 * A step that waits for a module to learn of something from an integration event waits 30 seconds, locally and in CI,
 * and as long as `E2E_EVENT_WAIT_SECONDS` says where that is set (x1-staging.yml, on staging straight after a deploy,
 * #650). When the wait runs out, the failure names what did not happen and why its last attempt failed, since the
 * staging run keeps no trace and its log is all there is.
 */
test.describe('waiting for events', () => {
  const variable = 'E2E_EVENT_WAIT_SECONDS';
  let before: string | undefined;
  test.beforeEach(() => {
    before = process.env[variable];
  });
  test.afterEach(() => {
    if (before === undefined) {
      delete process.env[variable];
    } else {
      process.env[variable] = before;
    }
  });

  test('the wait is 30 seconds unless the environment sets it', () => {
    delete process.env[variable];
    expect(eventWait()).toBe(30_000);

    process.env[variable] = '180';
    expect(eventWait()).toBe(180_000);
  });

  for (const value of ['', 'three', '0', '-5', '2.5', '601']) {
    test(`a wait of "${value}" is refused, naming the variable`, () => {
      process.env[variable] = value;
      expect(() => eventWait()).toThrow(/E2E_EVENT_WAIT_SECONDS/);
    });
  }

  test('a wait that runs out names what did not happen and why its last attempt failed', async ({ page }) => {
    process.env[variable] = '2';
    await page.setContent('<!doctype html><title>x</title><h1>Schulung zuweisen</h1>');

    const started = Date.now();
    const failure = await untilEventsArrive('Compliance lists the course and the employee in the wizard', async () => {
      await expect(page.getByRole('button', { name: 'Hygiene wählen' }), 'the wizard lists the course').toBeVisible({
        timeout: 200,
      });
    }).then(
      () => undefined,
      (error: unknown) => (error instanceof Error ? error.message : String(error)),
    );

    expect(failure, 'the wait did not fail').toBeDefined();
    expect(Date.now() - started).toBeLessThan(10_000);
    expect(failure).toContain('Compliance lists the course and the employee in the wizard');
    expect(failure).toContain('2 s');
    expect(failure).toContain('the wizard lists the course');
  });

  test('the wait is added to the test timeout, so the timeout never cuts it short', async () => {
    test.setTimeout(3_000);
    process.env[variable] = '8';
    const started = Date.now();

    await untilEventsArrive('the event arrives', async () => {
      expect(Date.now() - started, 'the event has not arrived yet').toBeGreaterThan(4_000);
    });
  });
});
