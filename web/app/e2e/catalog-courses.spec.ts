import AxeBuilder from '@axe-core/playwright';
import { expect, type Locator, type Page, test } from '@playwright/test';
import {
  courseTitle,
  onePixelPng,
  pharmacyName,
  publishCourse,
  publishedDescription,
  registerPharmacy,
  signInTo,
} from './compliance';

// The catalog (#504) against the AppHost, with no route mocked. Through the host's API the editor publishes a course
// with a description and a PNG thumbnail, and the developer registers a pharmacy they manage; on /catalog the developer
// finds the course's card by its heading, with its description and its picture loaded from the blob store (which also
// proves the CSP's img-src lets it in), and assigns it from the card: the wizard opens with the course chosen. Keycloak's
// login is English.

const listHeading = 'Veröffentlichte Schulungen';

/** The list of published courses on /catalog. */
const listOf = (page: Page) => page.getByRole('region', { name: listHeading }).getByRole('list');

/** A course's card in the list, by its heading. */
const cardOf = (page: Page, title: string) =>
  listOf(page)
    .getByRole('listitem')
    .filter({ has: page.getByRole('heading', { name: title, level: 3 }) });

/** Publishes a course with a thumbnail and registers a pharmacy the developer manages, signed in to it on /catalog. */
async function catalogWithCourse(page: Page, label: string) {
  const title = courseTitle(label);
  await publishCourse(page.request, title, { thumbnail: onePixelPng });
  const name = pharmacyName(label);
  await registerPharmacy(page.request, name);
  await signInTo(page, name);
  await page.goto('/catalog');
  await expect(page.getByRole('heading', { name: 'Schulungskatalog', level: 1 })).toBeVisible();
  return title;
}

/** Axe's colour-contrast violations in the list's section, as e2e/learning-my-courses.spec.ts reads them. */
async function contrastViolations(page: Page) {
  const section = page.getByRole('region', { name: listHeading });
  const selector = `section[aria-labelledby="${(await section.getAttribute('aria-labelledby')) ?? ''}"]`;
  const results = await new AxeBuilder({ page }).include(selector).withRules(['color-contrast']).analyze();
  return results.violations;
}

test(
  'the developer finds a published course’s card with its description and its picture, loaded',
  { tag: ['@catalog', '@compliance', '@editorial', '@organisation'] },
  async ({ page }) => {
    const title = await catalogWithCourse(page, 'Katalog');

    const card = cardOf(page, title);
    await expect(card).toBeVisible();
    await expect(card.getByText(publishedDescription, { exact: true })).toBeVisible();
    const image = card.locator('img');
    await expect(image).toHaveAttribute('alt', '');
    await expect(image).toHaveAttribute('loading', 'lazy');
    await image.scrollIntoViewIfNeeded();
    await expect
      .poll(() => image.evaluate((element: HTMLImageElement) => element.complete && element.naturalWidth))
      .toBeGreaterThan(0);
  },
);

test(
  'Zuweisen on a card opens the wizard with the course chosen, and the address loses its parameter',
  { tag: ['@catalog', '@compliance', '@editorial', '@organisation'] },
  async ({ page }) => {
    const title = await catalogWithCourse(page, 'Katalog Zuweisen');

    await cardOf(page, title)
      .getByRole('link', { name: `Zuweisen: ${title}` })
      .click();

    await expect(page.getByRole('heading', { name: 'Schulung zuweisen', level: 1 })).toBeVisible();
    await expect(page.getByRole('status').filter({ hasText: `Gewählt: ${title}` })).toBeVisible();
    await expect(page).toHaveURL(/\/compliance\/assign$/);
    await page.getByRole('button', { name: 'Weiter' }).click();
    await expect(page.getByRole('heading', { name: 'Teilnehmende wählen', level: 2 })).toBeVisible();
  },
);

test(
  'on a phone, the catalog never scrolls sideways and its cards are one column',
  { tag: ['@catalog', '@compliance', '@editorial', '@organisation'] },
  async ({ page }) => {
    const label = 'Katalog Telefon';
    const second = courseTitle(label);
    await publishCourse(page.request, second);
    const first = await catalogWithCourse(page, label);

    await page.setViewportSize({ width: 375, height: 812 });
    await page.reload();
    const firstCard = cardOf(page, first);
    const secondCard = cardOf(page, second);
    await expect(firstCard).toBeVisible();
    await expect(secondCard).toBeAttached();
    const [firstBox, secondBox] = [await firstCard.boundingBox(), await secondCard.boundingBox()];
    expect(firstBox?.x).toBe(secondBox?.x);
    expect(firstBox?.width).toBe(secondBox?.width);
    expect(await page.evaluate(() => document.documentElement.clientWidth)).toBe(375);
    expect(await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth)).toBe(
      false,
    );
  },
);

test(
  'the cards keep their contrast in the light and the dark theme',
  { tag: ['@catalog', '@compliance', '@editorial', '@organisation'] },
  async ({ page }) => {
    const title = await catalogWithCourse(page, 'Katalog Kontrast');
    await expect(cardOf(page, title)).toBeVisible();

    await expect(page.locator('html')).not.toHaveClass(/\bdark\b/);
    expect(await contrastViolations(page)).toEqual([]);

    await page.evaluate(() => {
      localStorage.setItem('theme', 'dark');
    });
    await page.reload();
    await expect(page.locator('html')).toHaveClass(/\bdark\b/);
    await expect(cardOf(page, title)).toBeVisible();
    expect(await contrastViolations(page)).toEqual([]);
  },
);

/** The width over the height of an element's box, as the browser lays it out. */
async function aspectOf(locator: Locator) {
  const box = await locator.boundingBox();
  expect(box, 'the element has a box').not.toBeNull();
  return { ratio: (box?.width ?? 0) / (box?.height ?? 1), box };
}

// #504's verify: the placeholder of a course without a picture has the shape of a picture, 16:9, so every card in a
// row is as tall as the others (it was square: 304.7×304.7 at 1280 px).
test(
  'a course without a picture shows a placeholder of a picture’s shape, 16:9, on the desktop and on a phone',
  { tag: ['@catalog', '@compliance', '@editorial', '@organisation'] },
  async ({ page }) => {
    const label = 'Katalog Platzhalter';
    const title = courseTitle(label);
    await publishCourse(page.request, title);
    const name = pharmacyName(label);
    await registerPharmacy(page.request, name);
    await signInTo(page, name);

    for (const viewport of [
      { width: 1280, height: 800 },
      { width: 375, height: 812 },
    ]) {
      await page.setViewportSize(viewport);
      await page.goto('/catalog');
      const placeholder = cardOf(page, title).locator('[data-slot="course-thumbnail-placeholder"]');
      await expect(placeholder).toBeVisible();
      const { ratio, box } = await aspectOf(placeholder);
      expect(
        Math.abs(ratio - 16 / 9),
        `the placeholder at ${viewport.width} px is ${box?.width}×${box?.height}, not 16:9`,
      ).toBeLessThanOrEqual(0.02);
    }
  },
);
