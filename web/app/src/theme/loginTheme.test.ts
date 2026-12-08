import { existsSync, readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { basename, dirname, resolve } from 'node:path';
import { describe, expect, test } from 'vitest';

// #502: the realm's Keycloak pages wear a login theme of the project's own, in the AppHost's Keycloak build context. It
// holds the app's tokens, font and logo as copies, since Keycloak serves it from another origin than the app; these tests
// keep the copies equal to the originals. Read from disk, relative to web/app where Vitest runs, as font.test.ts does.
const theme = '../../src/AppHost/keycloak/themes/pharma-training/login/resources';
const themeStylesheet = `${theme}/css/pharma-training.css`;
const appStylesheet = 'src/index.css';
const packages = createRequire(import.meta.url);
const fontPackage = '@fontsource-variable/inter';

// The tokens the theme takes from index.css, under their own names (spec 1.3, item 2).
const tokens = [
  'radius',
  'background',
  'foreground',
  'card',
  'card-foreground',
  'muted-foreground',
  'border',
  'input',
  'primary',
  'primary-foreground',
  'primary-hover',
  'ring',
  'destructive',
  'elevation-1',
  'brand-blue',
  'brand-turquoise',
  'backdrop-from',
  'backdrop-to',
  'backdrop-glow',
];

// index.css's palettes and the theme's, each over the light one it inherits what it leaves out from (--radius): the theme
// keys dark on the class keycloak.v2 puts on <html> while the system is dark, which also switches PatternFly's own palette.
const palettes = [
  { name: 'light', app: [':root'], theme: [':root'] },
  { name: 'dark', app: [':root', '.dark'], theme: [':root', ':root.pf-v5-theme-dark'] },
];

// The subsets the theme ships: latin and latin-ext cover English and German.
const subsets = ['inter-latin-wght-normal.woff2', 'inter-latin-ext-wght-normal.woff2'];

/** A URL the browser would fetch from another host: https://…, //… or any other scheme with a host. */
const remote = /^(?:[a-z][a-z\d+.-]*:)?\/\//i;

function read(path: string): string {
  if (!existsSync(path)) {
    throw new Error(`${path} does not exist (spec #502, 1.3).`);
  }
  return readFileSync(path, 'utf8');
}

function withoutComments(css: string): string {
  return css.replace(/\/\*[\s\S]*?\*\//g, '');
}

/** The custom properties every rule whose selector is exactly `selector` declares, the last one winning. */
function customProperties(css: string, selector: string): Map<string, string> {
  const found = new Map<string, string>();
  for (const [, selectors = '', body = ''] of withoutComments(css).matchAll(/([^{};]+)\{([^{}]*)\}/g)) {
    if (!selectors.split(',').some((candidate) => candidate.trim() === selector)) {
      continue;
    }
    for (const [, name = '', value = ''] of body.matchAll(/--([\w-]+)\s*:\s*([^;]+);/g)) {
      found.set(name, value.replace(/\s+/g, ' ').trim());
    }
  }
  return found;
}

/** The custom properties in force under the last of `selectors`, each overriding those before it. */
function cascade(css: string, selectors: string[]): Map<string, string> {
  return new Map(selectors.flatMap((selector) => [...customProperties(css, selector)]));
}

/** Every @font-face rule's declarations, by property. */
function fontFaces(css: string): Map<string, string>[] {
  return [...withoutComments(css).matchAll(/@font-face\s*\{([^}]*)\}/g)].map(([, body = '']) => {
    const declarations = new Map<string, string>();
    for (const [, name = '', value = ''] of body.matchAll(/([\w-]+)\s*:\s*([^;]+);/g)) {
      declarations.set(name, value.replace(/\s+/g, ' ').trim());
    }
    return declarations;
  });
}

/** Every URL a stylesheet loads: its imports, quoted or in url(), and its other url()s. */
function urls(stylesheet: string): string[] {
  return [
    ...[...stylesheet.matchAll(/@import\s+['"]([^'"]+)['"]/g)].map(([, url = '']) => url),
    ...[...stylesheet.matchAll(/url\(\s*['"]?([^'")\s]+)/g)].map(([, url = '']) => url),
  ];
}

describe('the login theme', () => {
  describe.each(palettes)('$name palette', (palette) => {
    test.each(tokens)(`--%s equals index.css's`, (token) => {
      const app = cascade(read(appStylesheet), palette.app).get(token);
      const copy = cascade(read(themeStylesheet), palette.theme).get(token);
      const appSelector = palette.app.at(-1);
      const themeSelector = palette.theme.at(-1);

      expect(app, `index.css's ${appSelector} has no --${token}`).toBeDefined();
      expect(
        copy,
        `The login theme's ${themeSelector} should give --${token} index.css's ${appSelector} value, ${app}: copy it from ` +
          `src/index.css into ${themeStylesheet} (a fabric change of the colour scheme repaints index.css alone).`,
      ).toBe(app);
    });
  });

  test.each(subsets)('ships %s byte for byte as the font package does', (file) => {
    const original = resolve(dirname(packages.resolve(fontPackage)), 'files', file);
    const copy = `${theme}/fonts/${file}`;

    expect(
      existsSync(copy) && readFileSync(copy).equals(readFileSync(original)),
      `${copy} should be ${fontPackage}/files/${file}: copy the file from the package after a version bump.`,
    ).toBe(true);
  });

  test.each(subsets)("declares %s's face as the font package does, but for src", (file) => {
    const packaged = fontFaces(read(packages.resolve(fontPackage))).find((face) =>
      (face.get('src') ?? '').includes(`/${file}`),
    );
    const own = fontFaces(read(themeStylesheet)).find((face) =>
      urls(face.get('src') ?? '').some((url) => basename(url) === file),
    );

    expect(packaged, `${fontPackage} declares no face for ${file}`).toBeDefined();
    expect(own, `${themeStylesheet} declares no @font-face whose src is ../fonts/${file}`).toBeDefined();
    const withoutSource = (face: Map<string, string> | undefined) =>
      Object.fromEntries([...(face ?? new Map<string, string>())].filter(([name]) => name !== 'src'));
    expect(
      withoutSource(own),
      `The theme's face for ${file} should equal ${fontPackage}'s but for src: copy it from the package after a version bump.`,
    ).toEqual(withoutSource(packaged));
    expect(urls(own?.get('src') ?? '')).toEqual([`../fonts/${file}`]);
  });

  test("shows the app's logo, byte for byte public/favicon.svg", () => {
    const copy = `${theme}/img/logo.svg`;

    expect(
      existsSync(copy) && readFileSync(copy).equals(readFileSync('public/favicon.svg')),
      `${copy} should be public/favicon.svg: copy it after the logo changes.`,
    ).toBe(true);
  });

  // A font host or CDN would learn every visitor's address, as font.test.ts says for the app.
  test('loads nothing from another host', () => {
    const loaded = urls(read(themeStylesheet));

    expect(loaded).not.toEqual([]);
    expect(loaded.filter((url) => remote.test(url))).toEqual([]);
  });
});
