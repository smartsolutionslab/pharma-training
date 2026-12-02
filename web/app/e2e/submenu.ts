import type { Locator, Page } from '@playwright/test';

// Chooses an item of an open submenu the way a mouse does: the pointer travels to it in steps, then clicks it (#570).
// reka-ui tells a pointer heading for a submenu from one leaving the menu by the direction it last moved, and starts
// out assuming "right"; the user menu's submenus open to the left, at the window's edge, so Playwright's single jump
// from the sub-trigger reads as leaving, and the submenu closes under the click. Moving in steps gives it a direction.
export async function chooseInSubmenu(page: Page, item: Locator): Promise<void> {
  await item.waitFor({ state: 'visible' });
  const box = await item.boundingBox();
  if (box === null) {
    throw new Error('The submenu item has no box to move the pointer to.');
  }
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2, { steps: 15 });
  await item.click();
}
