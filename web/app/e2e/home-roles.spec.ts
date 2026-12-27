import { expect, test } from '@playwright/test';
import {
  assignThroughApi,
  courseTitle,
  daysAhead,
  germanDate,
  pharmacyName,
  publishCourse,
  registerPharmacy,
  signInTo,
} from './compliance';
import { coursePlayerAddress } from './coursePlayer';

// The start page by role (#614) against the AppHost, with no route mocked. Through the host's API, the editor
// publishes a course and the developer registers a pharmacy of which they are the only member and the manager, and
// assigns the course to themself there. On the start page the developer finds it among their open courses with its
// deadline, and their team's open and overdue mandatory courses in figures; the editors' block is not theirs.

test(
  'the developer finds their open course and their team in figures on the start page, and no editor block',
  { tag: ['@catalog', '@compliance', '@editorial', '@learning', '@organisation'] },
  async ({ page }) => {
    const name = pharmacyName('Startseite');
    const title = courseTitle('Startseite');
    const dueDate = daysAhead(10);
    const pharmacy = await registerPharmacy(page.request, name);
    const courseId = await publishCourse(page.request, title);
    await assignThroughApi(page.request, pharmacy, courseId, pharmacy.developerPersonId, dueDate);

    await signInTo(page, name);
    await page.goto('/');

    const courses = page.getByRole('region', { name: 'Meine offenen Schulungen' });
    const course = courses.getByRole('listitem').filter({ has: page.getByRole('heading', { name: title, level: 3 }) });
    await expect(course).toBeVisible();
    await expect(course.getByText(`Fällig am ${germanDate(dueDate)}`, { exact: true })).toBeVisible();
    await expect(courses.getByText('Eine offene Schulung', { exact: true })).toBeVisible();
    await expect(courses.getByRole('link', { name: 'Meine Schulungen' })).toHaveAttribute('href', '/learning');

    const team = page.getByRole('region', { name: 'Ihr Team' });
    const figure = (term: string) =>
      team.getByRole('term').filter({ hasText: term }).locator('xpath=..').getByRole('definition');
    await expect(figure('Offene Pflichtschulungen')).toHaveText('1');
    await expect(figure('Davon überfällig')).toHaveText('0');
    await expect(team.getByRole('link', { name: 'Team-Matrix' })).toHaveAttribute('href', '/compliance');

    await expect(page.getByRole('region', { name: 'In der Redaktion' })).toHaveCount(0);

    await course.getByRole('link', { name: title }).click();
    await expect(page).toHaveURL(coursePlayerAddress());
  },
);
