import { expect, test } from 'vitest';
import { initialsOf } from './initials';

// The avatar's letters: the first character of each of the first two words, upper-cased, a whole character each.
test.each([
  { name: 'developer', initials: 'D' },
  { name: 'Anna Schmidt', initials: 'AS' },
  { name: 'anna maria schmidt', initials: 'AM' },
  { name: '  Ärztin   Özdemir ', initials: 'ÄÖ' },
  { name: '', initials: '' },
  { name: '   ', initials: '' },
  { name: '𝒜da Lovelace', initials: '𝒜L' },
])('the initials of "$name" are "$initials"', ({ name, initials }) => {
  expect(initialsOf(name)).toBe(initials);
});
