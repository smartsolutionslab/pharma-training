import { expect } from '@playwright/test';

/** How long a step waits for a module to learn of something from an integration event. */
export function eventWait() {
  return 30_000;
}

/** Repeats the attempt until it passes or the wait runs out. */
export async function untilEventsArrive(what: string, attempt: () => Promise<void>) {
  await expect(attempt).toPass({ timeout: eventWait() });
}
