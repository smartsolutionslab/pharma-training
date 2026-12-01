import { fireEvent, render } from '@testing-library/vue';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import CourseThumbnail from './CourseThumbnail.vue';
import { resetThumbnailUrls } from './thumbnailUrls';

// A course's picture on its card (#504): the image, decorative because the course's title is the heading right below it
// (alt=""), loaded lazily in a box of its own size; or, for a course without one or an image that fails to load, a
// placeholder in the brand's gradient with the logo's mark, hidden from screen readers. A newly signed URL for the same
// blob is not taken for 10 minutes (thumbnailUrls.ts), so a refetch does not download the image again.

const minute = 60_000;
const receivedAt = Date.UTC(2026, 11, 1, 9, 0, 0);

const signed = (signature: string, version = '0198c1a0-0000-7000-8000-0000000000d1') =>
  `https://pharmatraining.blob.core.windows.net/catalog/course-versions/${version}/thumbnail.png?sv=2025-05-05&sig=${signature}`;

const imageIn = (container: Element) => container.querySelector('img');
const placeholderIn = (container: Element) => container.querySelector('[data-slot="course-thumbnail-placeholder"]');

// The card asks the memo with the clock's time: the tests' clock stands at the answer's receipt until a test moves it.
beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(receivedAt);
  resetThumbnailUrls();
});
afterEach(() => {
  vi.useRealTimers();
});

test('with a URL, the image shows it, decorative, lazy, in a box of its own size, and no placeholder', () => {
  const { container } = render(CourseThumbnail, { props: { url: signed('first'), receivedAt } });

  const image = imageIn(container);
  expect(image).not.toBeNull();
  expect(image).toHaveAttribute('src', signed('first'));
  expect(image).toHaveAttribute('alt', '');
  expect(image).toHaveAttribute('loading', 'lazy');
  expect(image).toHaveAttribute('decoding', 'async');
  expect(image).toHaveAttribute('referrerpolicy', 'no-referrer');
  expect(image).toHaveAttribute('width', '640');
  expect(image).toHaveAttribute('height', '360');
  expect(image).toHaveClass('aspect-video', 'w-full', 'object-cover');
  expect(placeholderIn(container)).toBeNull();
});

test('without a URL, no image: a placeholder hidden from screen readers, in the brand’s gradient with its mark', () => {
  const { container } = render(CourseThumbnail, { props: { url: null, receivedAt } });

  expect(imageIn(container)).toBeNull();
  const placeholder = placeholderIn(container);
  expect(placeholder).not.toBeNull();
  expect(placeholder).toHaveAttribute('aria-hidden', 'true');
  expect(placeholder).toHaveClass('aspect-video');
  expect(placeholder?.outerHTML).toContain('--brand-blue');
  expect(placeholder?.outerHTML).toContain('--brand-turquoise');
  expect(placeholder?.querySelector('svg')).not.toBeNull();
  expect(placeholder).toHaveTextContent(/^$/);
});

test('an image that fails to load gives way to the placeholder', async () => {
  const { container } = render(CourseThumbnail, { props: { url: signed('expired'), receivedAt } });

  const image = imageIn(container);
  expect(image).not.toBeNull();
  await fireEvent.error(image ?? container);

  expect(imageIn(container)).toBeNull();
  expect(placeholderIn(container)).not.toBeNull();
});

test('after a failed image, a new URL is tried: the image shows again, with the new URL', async () => {
  const { container, rerender } = render(CourseThumbnail, { props: { url: signed('expired'), receivedAt } });
  await fireEvent.error(imageIn(container) ?? container);
  expect(placeholderIn(container)).not.toBeNull();

  // The same blob, signed anew a minute later: the failed URL was forgotten, so the new one is used.
  vi.setSystemTime(receivedAt + minute);
  await rerender({ url: signed('renewed'), receivedAt: receivedAt + minute });

  expect(imageIn(container)).toHaveAttribute('src', signed('renewed'));
  expect(placeholderIn(container)).toBeNull();
});

test('a URL signed anew for the same blob within 10 minutes keeps the first src: the browser loads nothing again', async () => {
  const { container, rerender } = render(CourseThumbnail, { props: { url: signed('first'), receivedAt } });
  expect(imageIn(container)).toHaveAttribute('src', signed('first'));

  vi.setSystemTime(receivedAt + 3 * minute);
  await rerender({ url: signed('second'), receivedAt: receivedAt + 3 * minute });

  expect(imageIn(container)).toHaveAttribute('src', signed('first'));
});
