import { expect, test } from '@playwright/test';
import { signIn } from './signIn';

// A tablet held upright, the sidebar expanded beside the page: the certificates' table fits the room it has, a ready
// PDF's action included, and nothing scrolls sideways (#501's CI run 46658432340 at 768 px).
test.use({ viewport: { width: 768, height: 1024 } });

/** Three certificates whose PDFs are ready, with course titles as long as the e2e runs make them. */
const certificates = ['Bestätigung', 'Export', 'Test bestehen'].map((label, index) => ({
  certificateId: `0198c1a0-0000-7000-8000-00000000000${index + 1}`,
  courseTitle: `0 E2E 8203867406814934${index} ${label}`,
  issuedOn: '2026-12-01',
  validUntil: '2027-12-01',
  validity: 'Valid',
  documentReady: true,
}));

test(
  'on a tablet the certificates with ready PDFs fit beside the sidebar',
  { tag: '@certification' },
  async ({ page }) => {
    await page.route(/\/api\/certification\/me\/certificates(\?|$)/, (route) =>
      route.fulfill({ json: { items: certificates, totalCount: certificates.length, page: 1, pageSize: 20 } }),
    );
    await signIn(page);
    await page.goto('/certification');
    await expect(page.getByRole('navigation', { name: 'Bereiche' })).toBeVisible();

    const open = page.getByRole('button', { name: `PDF öffnen für ${certificates[2]?.courseTitle ?? ''}` });
    await expect(open).toBeAttached();
    const box = await open.boundingBox();
    expect(box).not.toBeNull();
    expect((box?.x ?? 0) + (box?.width ?? 0)).toBeLessThanOrEqual(768);
    expect(await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth)).toBe(
      false,
    );
  },
);
