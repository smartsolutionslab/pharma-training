import { expect, test } from '@playwright/test';
import { pharmacyName, registerPharmacy } from './compliance';
import { signIn } from './signIn';

// The start page asks a member of several pharmacies to choose one. On a 375 px phone a long pharmacy name wraps inside
// its button rather than pushing the page wider than the screen.

test.use({ viewport: { width: 375, height: 812 } });

test(
  'a long pharmacy name on the start page wraps and nothing scrolls sideways',
  { tag: ['@compliance', '@organisation'] },
  async ({ page, request }) => {
    const long = pharmacyName('Gesundheitszentrumsapotheke am Hauptbahnhof Nordwestseite mit Botendienst');
    await registerPharmacy(request, long);
    await registerPharmacy(request, pharmacyName('Zweite'));

    await signIn(page);

    const choice = page.getByRole('button', { name: new RegExp(`^${long}`) });
    await expect(choice).toBeVisible();
    const box = await choice.boundingBox();
    expect(box).not.toBeNull();
    expect((box?.x ?? 0) + (box?.width ?? 0)).toBeLessThanOrEqual(375);
    expect(await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth)).toBe(
      false,
    );
  },
);
