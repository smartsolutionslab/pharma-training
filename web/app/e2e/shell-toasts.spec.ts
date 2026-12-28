import { expect, type Page, test } from '@playwright/test';
import { signIn } from './signIn';

// A toast floats above the page (vue-sonner's own stylesheet): while it shows and when it goes, the page keeps its
// place. Without the stylesheet the toasts are a column beside the page, which narrows it and moves it as each toast
// comes and goes, under the pointer of a user who is dragging something (#574's flaky drag).

const box = async (page: Page, name: string) =>
  page.getByRole('heading', { name, level: 1 }).evaluate((element) => {
    const { left, top, width } = element.getBoundingClientRect();
    return { left, top: top + window.scrollY, width };
  });

test(
  'a toast takes no room from the page: the page keeps its place while it shows and once it is gone',
  { tag: ['@app', '@editorial'] },
  async ({ page }) => {
    const title = `E2E Toast ${Date.now()}`;
    await signIn(page, 'editor');
    await page.goto('/editorial');
    await page.getByRole('button', { name: 'Neue Schulung' }).first().click();
    const dialog = page.getByRole('dialog', { name: 'Neue Schulung anlegen' });
    await dialog.getByRole('textbox', { name: 'Titel' }).fill(title);
    await dialog.getByRole('button', { name: 'Anlegen', exact: true }).click();
    await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible();

    const toast = page.getByRole('status').filter({ hasText: `Die Schulung ${title} wurde angelegt.` });
    await expect(toast).toBeVisible();
    const whileShown = await box(page, title);

    // A toast closes by itself after four seconds.
    await expect(toast).toBeHidden({ timeout: 15_000 });
    expect(await box(page, title)).toEqual(whileShown);
  },
);
