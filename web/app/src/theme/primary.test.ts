import { readFileSync } from 'node:fs';
import { expect, test } from 'vitest';

// Read from disk, relative to web/app where Vitest runs, as contrast.test.ts does.
const styles = readFileSync('src/index.css', 'utf8');

function palette(selector: ':root' | '.dark') {
  const start = styles.indexOf(`${selector} {`);
  return styles.slice(start, styles.indexOf('}', start));
}

function value(selector: ':root' | '.dark', name: string) {
  return new RegExp(`--${name}: ([^;]+);`).exec(palette(selector))?.[1];
}

// The primary colour is the project's own softer blue, which leans towards the brand's turquoise (docs/adr/0063), not
// the colour scheme's blue: a `fabric change` or `fabric upgrade` that repaints the palettes must keep it.
test.each([
  [':root', 'oklch(0.545 0.145 247.506)', 'oklch(0.6 0.15 247)'],
  ['.dark', 'oklch(0.72 0.125 245)', 'oklch(0.65 0.14 247)'],
] as const)(
  'the %s palette has the softer blue as its primary colour, its sidebar and its focus ring',
  (selector, primary, ring) => {
    expect(value(selector, 'primary')).toBe(primary);
    expect(value(selector, 'sidebar-primary')).toBe(primary);
    expect(value(selector, 'ring')).toBe(ring);
    expect(value(selector, 'sidebar-ring')).toBe(ring);
  },
);
