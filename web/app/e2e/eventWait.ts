import { expect, test } from '@playwright/test';

const variable = 'E2E_EVENT_WAIT_SECONDS';
const defaultSeconds = 30;
const longestSeconds = 600;

/**
 * How long a step waits for a module to learn of something from an integration event, in milliseconds: 30 seconds,
 * locally and in CI, unless `E2E_EVENT_WAIT_SECONDS` says otherwise. x1-staging.yml sets it, since its run starts
 * within seconds of a deploy, while staging's new revisions settle (#650). A value that is not a whole number of seconds
 * from 1 to 600 is refused, naming the variable, rather than silently taken as the default.
 */
export function eventWait() {
  const value = process.env[variable];
  if (value === undefined) return defaultSeconds * 1_000;
  const seconds = /^\d+$/.test(value) ? Number(value) : Number.NaN;
  if (!(seconds >= 1 && seconds <= longestSeconds)) {
    throw new Error(`${variable} is "${value}"; set it to a whole number of seconds from 1 to ${longestSeconds}.`);
  }
  return seconds * 1_000;
}

/**
 * Repeats the attempt until it passes or the event wait runs out. The wait is added to the test's timeout, so a longer
 * wait on staging is never cut short by it. When it runs out, the failure names what did not happen and the first line
 * of its last attempt's error, since the staging run keeps no trace and Playwright's own message for `toPass` names
 * neither.
 */
export async function untilEventsArrive(what: string, attempt: () => Promise<void>) {
  const wait = eventWait();
  const testInfo = test.info();
  if (testInfo.timeout > 0) {
    testInfo.setTimeout(testInfo.timeout + wait);
  }
  let last: unknown;
  try {
    await expect(async () => {
      try {
        await attempt();
      } catch (error) {
        last = error;
        throw error;
      }
    }).toPass({ timeout: wait });
  } catch (error) {
    const reason = last instanceof Error ? last.message : String(last ?? error);
    const firstLine = reason.split('\n').find((line) => line.trim() !== '') ?? reason;
    throw new Error(`${what} did not happen within ${wait / 1_000} s. The last attempt failed: ${firstLine.trim()}`, {
      cause: error,
    });
  }
}
