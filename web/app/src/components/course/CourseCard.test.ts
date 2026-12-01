import { render, screen, within } from '@testing-library/vue';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { h } from 'vue';
import CourseCard from './CourseCard.vue';
import { resetThumbnailUrls } from './thumbnailUrls';

// One course on a card (#504), the same in the catalog, the course step and my courses: its picture (or the placeholder),
// its title as the card's level-3 heading, its description as plain text clipped to three lines, and the surface's own
// meta and actions in the footer. The card is opaque content: bg-card and the first elevation, never glass.

const receivedAt = Date.UTC(2026, 11, 1, 9, 0, 0);
const thumbnailUrl =
  'https://pharmatraining.blob.core.windows.net/catalog/course-versions/0198c1a0-0000-7000-8000-0000000000d1/thumbnail.png?sv=2025-05-05&sig=abc';

const course = {
  title: 'Hygiene in der Apotheke',
  description: 'Hände, Flächen und Geräte: wie die Apotheke Keime fernhält.',
  thumbnailUrl,
  receivedAt,
};

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(receivedAt);
  resetThumbnailUrls();
});
afterEach(() => {
  vi.useRealTimers();
});

/** The card itself: shadcn-vue's Card, which marks itself with data-slot="card". */
const cardIn = (container: Element) => container.querySelector<HTMLElement>('[data-slot="card"]');

test('the title is the card’s level-3 heading', () => {
  render(CourseCard, { props: course });

  expect(screen.getByRole('heading', { level: 3, name: 'Hygiene in der Apotheke' })).toBeInTheDocument();
});

test('the description is text: markup in it shows as its characters, never as markup', () => {
  const { container } = render(CourseCard, { props: { ...course, description: 'Mit <b>x</b> und mehr.' } });

  expect(screen.getByText('Mit <b>x</b> und mehr.')).toBeInTheDocument();
  expect(container.querySelector('b')).toBeNull();
});

test('a course without a description shows no paragraph for it, and no words in its place', () => {
  const { container } = render(CourseCard, { props: { ...course, description: null } });

  const card = cardIn(container);
  expect(card).not.toBeNull();
  expect(card?.querySelectorAll('p')).toHaveLength(0);
  expect(card).toHaveTextContent(/^Hygiene in der Apotheke$/);
});

test('the description keeps its line breaks and is clipped to three lines only to the eye', () => {
  render(CourseCard, { props: { ...course, description: 'Erste Zeile.\nZweite Zeile.' } });

  const description = screen.getByText(/Erste Zeile\./);
  expect(description.tagName).toBe('P');
  expect(description.textContent).toBe('Erste Zeile.\nZweite Zeile.');
  expect(description).toHaveClass('whitespace-pre-line', 'line-clamp-3', 'text-muted-foreground');
});

test('the picture is decorative: no image with a name, the title says what the card is', () => {
  const { container } = render(CourseCard, { props: course });

  expect(container.querySelector('img')).toHaveAttribute('alt', '');
  expect(screen.queryAllByRole('img')).toEqual([]);
});

test('a course without a picture shows the placeholder', () => {
  const { container } = render(CourseCard, { props: { ...course, thumbnailUrl: null } });

  expect(container.querySelector('img')).toBeNull();
  expect(container.querySelector('[data-slot="course-thumbnail-placeholder"]')).not.toBeNull();
});

test('the meta and the actions render in the card, the actions after the description', () => {
  const { container } = render(CourseCard, {
    props: course,
    slots: {
      meta: () => h('span', null, 'Version 2'),
      actions: () => h('button', { type: 'button' }, 'Zuweisen'),
      'title-adornment': () => h('span', { 'data-testid': 'adornment' }, '✓'),
    },
  });

  const card = cardIn(container);
  expect(card).not.toBeNull();
  const inCard = within(card ?? document.body);
  const meta = inCard.getByText('Version 2');
  const action = inCard.getByRole('button', { name: 'Zuweisen' });
  const description = inCard.getByText(course.description);
  expect(description.compareDocumentPosition(action) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  expect(meta).toBeInTheDocument();
  // The adornment (the course step's check) sits beside the title, in its heading's row.
  const adornment = inCard.getByTestId('adornment');
  const heading = inCard.getByRole('heading', { level: 3 });
  expect(heading.parentElement?.contains(adornment)).toBe(true);
});

test('the card is opaque content: the card’s colour and the first elevation, never glass', () => {
  const { container } = render(CourseCard, { props: course });

  const card = cardIn(container);
  expect(card).toHaveClass('bg-card', 'text-card-foreground', 'shadow-elevation-1', 'border', 'h-full');
  expect(card?.className).not.toMatch(/backdrop-blur|shadow-(sm|md|lg)\b|bg-glass/);
});
