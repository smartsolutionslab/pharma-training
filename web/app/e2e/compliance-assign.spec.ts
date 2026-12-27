import { expect, type Locator, type Page, test } from '@playwright/test';
import {
  courseTitle,
  daysAhead,
  developer,
  pharmacyName,
  publishCourse,
  registerPharmacy,
  signInTo,
} from './compliance';

// Assigning a course (#37) against the AppHost, with no route mocked. Through the host's API, the realm's local user
// editor publishes a course and the developer registers a pharmacy they manage, of which they are the only member;
// Compliance learns of both through integration events, so the test waits until the catalog lists the course and
// Compliance lists the developer as a member. On the page, the developer chooses that pharmacy in the shell and assigns
// the course to themself; assigning it again names them as already assigned. Keycloak's login is English.

/** The wizard's step, by its heading, which takes the focus on entering it. */
const stepRegion = (page: Page, title: string) => page.getByRole('region', { name: title });

/** Goes through the wizard: the course, the developer, the due date and maybe a yearly repetition; then Zuweisen. */
async function assign(page: Page, course: string, options: { yearly: boolean }): Promise<Locator> {
  const steps = page.getByRole('list', { name: 'Schritte' });
  const next = page.getByRole('button', { name: 'Weiter', exact: true });

  const courseStep = stepRegion(page, 'Schulung wählen');
  await expect(steps.locator('[aria-current="step"]')).toContainText('Schulung');
  const choose = courseStep.getByRole('button', { name: `${course} wählen` });
  await choose.click();
  await expect(choose).toHaveAttribute('aria-pressed', 'true');
  await next.click();

  const learners = stepRegion(page, 'Teilnehmende wählen');
  await expect(learners.getByRole('heading', { name: 'Teilnehmende wählen', level: 2 })).toBeFocused();
  await expect(steps.locator('[aria-current="step"]')).toContainText('Teilnehmende');
  await learners.getByRole('checkbox', { name: `${developer} auswählen` }).check();
  await expect(learners.getByRole('status')).toHaveText('Eine Person ausgewählt');
  await next.click();

  const due = stepRegion(page, 'Fälligkeit festlegen');
  await expect(due.getByRole('heading', { name: 'Fälligkeit festlegen', level: 2 })).toBeFocused();
  await due.getByLabel('Fällig am').fill(daysAhead(30));
  if (options.yearly) {
    await due.getByRole('checkbox', { name: 'Jährlich wiederholen' }).check();
  }
  await next.click();

  const review = stepRegion(page, 'Zuweisung prüfen');
  await expect(review.getByRole('heading', { name: 'Zuweisung prüfen', level: 2 })).toBeFocused();
  await expect(review.getByRole('definition')).toHaveText([
    course,
    developer,
    /\d{4}$/,
    options.yearly ? 'Jährlich' : 'Keine',
  ]);
  await review.getByRole('button', { name: 'Zuweisen', exact: true }).click();

  const result = stepRegion(page, 'Ergebnis');
  await expect(result.getByRole('heading', { name: 'Ergebnis', level: 2 })).toBeFocused();
  return result;
}

test(
  'the developer assigns a published course to themself, and assigning it again names them as already assigned',
  { tag: ['@catalog', '@compliance', '@editorial', '@organisation'] },
  async ({ page }) => {
    const course = courseTitle();
    const pharmacy = pharmacyName('Apotheke');
    await publishCourse(page.request, course);
    await registerPharmacy(page.request, pharmacy);
    await signInTo(page, pharmacy);

    await page.goto('/compliance/assign');
    await expect(page.getByRole('heading', { name: 'Schulung zuweisen', level: 1 })).toBeVisible();

    const first = await assign(page, course, { yearly: false });
    await expect(first.getByText('Die Schulung wurde einer Person zugewiesen.', { exact: true })).toBeVisible();
    await expect(first.getByRole('list', { name: 'Nicht zugewiesen' })).toHaveCount(0);

    await first.getByRole('button', { name: 'Weitere Schulung zuweisen' }).click();
    await expect(page.getByRole('heading', { name: 'Schulung wählen', level: 2 })).toBeFocused();

    const again = await assign(page, course, { yearly: false });
    await expect(again.getByText('Die Schulung wurde niemandem zugewiesen.', { exact: true })).toBeVisible();
    await expect(again.getByRole('list', { name: 'Nicht zugewiesen' }).getByRole('listitem')).toHaveText([
      `${developer}: Diese Schulung ist bereits zugewiesen.`,
    ]);
  },
);

test.describe('on a tablet held upright', () => {
  // The desktop sidebar's breakpoint (docs/domain/README.md, "Geräte").
  test.use({ viewport: { width: 768, height: 1024 } });

  test(
    'the developer assigns a published course to themself, repeated yearly',
    { tag: ['@catalog', '@compliance', '@editorial', '@organisation'] },
    async ({ page }) => {
      const course = courseTitle();
      const pharmacy = pharmacyName('Tablet');
      await publishCourse(page.request, course);
      await registerPharmacy(page.request, pharmacy);
      await signInTo(page, pharmacy);

      await page.goto('/compliance/assign');
      await expect(page.getByRole('heading', { name: 'Schulung zuweisen', level: 1 })).toBeVisible();

      const result = await assign(page, course, { yearly: true });
      await expect(result.getByText('Die Schulung wurde einer Person zugewiesen.', { exact: true })).toBeVisible();
      expect(
        await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth),
      ).toBe(false);
    },
  );
});

// #504's verify: on the course step, a course's Choose button stays within its card, whatever the title's length (it
// was 331 px wide in a 288 px card, its label cut off by the card), and choosing it never scrolls the card's contents
// sideways.
test(
  'a course with a long title has its Choose button within its card, before and after choosing it',
  { tag: ['@catalog', '@compliance', '@editorial', '@organisation'] },
  async ({ page }) => {
    const course = courseTitle('Händedesinfektion und Flächenreinigung in der öffentlichen Apotheke');
    const pharmacy = pharmacyName('Lange Titel');
    await publishCourse(page.request, course);
    await registerPharmacy(page.request, pharmacy);
    await signInTo(page, pharmacy);

    for (const viewport of [
      { width: 1280, height: 800 },
      { width: 375, height: 812 },
    ]) {
      await page.setViewportSize(viewport);
      await page.goto('/compliance/assign');
      const courseStep = stepRegion(page, 'Schulung wählen');
      const item = courseStep
        .getByRole('listitem')
        .filter({ has: page.getByRole('heading', { name: course, level: 3 }) });
      const card = item.locator('[data-slot="card"]');
      const choose = item.getByRole('button', { name: `${course} wählen` });
      await expect(choose).toBeVisible();

      const within = async (moment: string) => {
        const [cardBox, buttonBox] = [await card.boundingBox(), await choose.boundingBox()];
        expect(cardBox, 'the card has a box').not.toBeNull();
        expect(buttonBox, 'the button has a box').not.toBeNull();
        const [outer, inner] = [
          cardBox ?? { x: 0, y: 0, width: 0, height: 0 },
          buttonBox ?? { x: 0, y: 0, width: 0, height: 0 },
        ];
        const where = `at ${viewport.width} px ${moment}: button ${inner.x}+${inner.width} in card ${outer.x}+${outer.width}`;
        expect(inner.x, where).toBeGreaterThanOrEqual(outer.x - 0.5);
        expect(inner.x + inner.width, where).toBeLessThanOrEqual(outer.x + outer.width + 0.5);
        expect(inner.y, where).toBeGreaterThanOrEqual(outer.y - 0.5);
        expect(inner.y + inner.height, where).toBeLessThanOrEqual(outer.y + outer.height + 0.5);
        // Neither the card nor anything in it has scrolled sideways to bring the button into view.
        const scrolled = await card.evaluate((element) =>
          [element, ...Array.from(element.querySelectorAll('*'))]
            .map((each) => each.scrollLeft)
            .filter((left) => left !== 0),
        );
        expect(scrolled, `${where}: sideways scroll in the card`).toEqual([]);
      };

      await within('before choosing');
      await choose.click();
      await expect(choose).toHaveAttribute('aria-pressed', 'true');
      await expect(choose).toBeFocused();
      await within('after choosing');
    }
  },
);
