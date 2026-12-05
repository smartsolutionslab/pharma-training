import { render, screen } from '@testing-library/vue';
import { expect, test } from 'vitest';
import { setLanguage } from '@/i18n';
import BuildVersion from './BuildVersion.vue';
import { noBuild } from './buildInfo';

// The sidebar's footer names the build the app runs: the commit it was built from, linked to it on GitHub, and when it
// was built for its deploy. Without them (the dev server, tests, CI's image) it says dev, and no date.
const commit = 'a1b2c3d4e5f60718293a4b5c6d7e8f9012345678';
const built = { commit, builtAt: new Date(2026, 11, 5, 14, 32) };

test('a deployed build names its short commit, linked to the commit, and the time it was built in the language', () => {
  render(BuildVersion, { props: { info: built } });

  const version = screen.getByRole('link', { name: 'Version a1b2c3d' });
  expect(version).toHaveTextContent('a1b2c3d');
  expect(version).toHaveAttribute('href', `https://github.com/smartsolutionslab/pharma-training/commit/${commit}`);
  const footer = version.parentElement;
  expect(footer).toHaveTextContent('a1b2c3d · 05.12.2026, 14:32');
  expect(footer).toHaveClass('text-caption', 'text-muted-foreground', 'tabular-nums');
  expect(screen.queryByText('dev')).not.toBeInTheDocument();
});

test('in English the date follows the English format', async () => {
  setLanguage('en-GB', { remember: false });
  render(BuildVersion, { props: { info: built } });

  expect(await screen.findByRole('link', { name: 'Version a1b2c3d' })).toBeInTheDocument();
  expect(screen.getByText('05/12/2026, 14:32')).toBeInTheDocument();
});

test('without a build it says dev, with no link and no date', () => {
  const { container } = render(BuildVersion, { props: { info: noBuild } });

  expect(screen.getByText('dev')).toBeInTheDocument();
  expect(screen.getByText('Version dev')).toHaveClass('sr-only');
  expect(screen.queryByRole('link')).not.toBeInTheDocument();
  expect(container.querySelector('time')).toBeNull();
  expect(container).not.toHaveTextContent('·');
});

test('it hides with the labels when the sidebar collapses to its icons', () => {
  const { container } = render(BuildVersion, { props: { info: noBuild } });

  expect(container.firstElementChild).toHaveClass('group-data-[collapsible=icon]:hidden');
});

test('without props it shows the build the app was built as, which in tests is none', () => {
  render(BuildVersion);

  expect(screen.getByText('dev')).toBeInTheDocument();
  expect(screen.queryByRole('link')).not.toBeInTheDocument();
});
