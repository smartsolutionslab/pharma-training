import { expect, test } from 'vitest';
import { buildInfo, noBuild, parseBuildInfo } from './buildInfo';

const commit = 'a1b2c3d4e5f60718293a4b5c6d7e8f9012345678';

test('a full commit and a UTC time are the build', () => {
  expect(parseBuildInfo(commit, '2026-12-05T14:32:00Z')).toEqual({
    commit,
    builtAt: new Date(Date.UTC(2026, 11, 5, 14, 32)),
  });
});

test('a commit in upper case is read in lower case', () => {
  expect(parseBuildInfo(commit.toUpperCase(), null).commit).toBe(commit);
});

test.each([null, undefined, '', 'a1b2c3d', `${commit}0`, 'g'.repeat(40), ` ${commit}`, 42])(
  'a commit of %s is no commit',
  (value) => {
    expect(parseBuildInfo(value, '2026-12-05T14:32:00Z').commit).toBeUndefined();
  },
);

test.each([null, undefined, '', 'yesterday', '2026-13-45T99:00:00Z', '1733409120', 42])(
  'a time of %s is no time',
  (value) => {
    expect(parseBuildInfo(commit, value).builtAt).toBeUndefined();
  },
);

test('without values there is no build', () => {
  expect(parseBuildInfo(null, null)).toEqual(noBuild);
});

test('tests run without build values, as the dev server and CI do', () => {
  expect(buildInfo).toEqual(noBuild);
});
