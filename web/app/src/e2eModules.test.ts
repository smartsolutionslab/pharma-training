import { execFileSync } from 'node:child_process';
import { readdirSync } from 'node:fs';
import { createRequire } from 'node:module';
import { expect, test } from 'vitest';

// CI passes --pass-with-no-tests when it selects a changed module's end-to-end tests by tag, so a module without a
// tagged test would run none and be green. Paths are relative to web/app, where Vitest runs.

interface Suite {
  suites?: Suite[];
  specs: { tags: string[] }[];
}

const tagsOf = (suite: Suite): string[] => [
  ...suite.specs.flatMap((spec) => spec.tags),
  ...(suite.suites ?? []).flatMap(tagsOf),
];

/** A module's folder as a tag may write it, as CI matches it: OrderManagement is @order-management. */
const plain = (name: string) => name.replaceAll('-', '').toLowerCase();

test('every module has an end-to-end test tagged with it', { timeout: 60_000 }, () => {
  const playwright = createRequire(import.meta.url).resolve('@playwright/test/cli');
  const list = execFileSync(process.execPath, [playwright, 'test', '--list', '--reporter=json'], { encoding: 'utf8' });
  const tagged = new Set((JSON.parse(list) as { suites: Suite[] }).suites.flatMap(tagsOf).map(plain));

  const modules = readdirSync('../../src/Modules', { withFileTypes: true })
    .filter((entry) => entry.isDirectory())
    .map((entry) => entry.name);

  expect(modules).not.toEqual([]);
  expect(
    modules.filter((module) => !tagged.has(plain(module))),
    'tag a test with @<module>',
  ).toEqual([]);
});
