import { beforeEach, expect, test } from 'vitest';
import { forgetThumbnailUrl, resetThumbnailUrls, stableThumbnailUrl } from './thumbnailUrls';

// Every answer signs its thumbnail URLs anew (ADR 0051: 15 minutes), so a refetch would change every card's src and the
// browser would download every image again (#509's review, N4). The memo hands back the first URL it was given for a
// blob (origin and path, stable per version) for 10 minutes from the answer that carried it, then takes the new one; an
// entry older than 15 minutes is never handed back, and an image that failed forgets its URL.

const minute = 60_000;
const start = Date.UTC(2026, 11, 1, 9, 0, 0);

/** A thumbnail URL as the host signs it: the blob's path, and a query that differs with each signing. */
const signed = (signature: string, version = '0198c1a0-0000-7000-8000-0000000000d1', container = 'catalog') =>
  `https://pharmatraining.blob.core.windows.net/${container}/course-versions/${version}/thumbnail.png?sv=2025-05-05&se=2026-12-01T09%3A15%3A00Z&rscd=attachment&sig=${signature}`;

beforeEach(() => {
  resetThumbnailUrls();
});

test('no URL is no URL', () => {
  expect(stableThumbnailUrl(null, start, start)).toBeNull();
});

test('the first URL for a blob is handed back as given', () => {
  expect(stableThumbnailUrl(signed('first'), start, start)).toBe(signed('first'));
});

test('a URL signed anew for the same blob 9 minutes later is the first one', () => {
  stableThumbnailUrl(signed('first'), start, start);

  const later = start + 9 * minute;
  expect(stableThumbnailUrl(signed('second'), later, later)).toBe(signed('first'));
});

test('10 minutes after the first, the new URL is taken and remembered from then on', () => {
  stableThumbnailUrl(signed('first'), start, start);

  const tenLater = start + 10 * minute;
  expect(stableThumbnailUrl(signed('second'), tenLater, tenLater)).toBe(signed('second'));
  const fifteenLater = start + 15 * minute;
  expect(stableThumbnailUrl(signed('third'), fifteenLater, fifteenLater)).toBe(signed('second'));
});

test('URLs for other blobs are not shared: another version, or the same version in another module’s container', () => {
  stableThumbnailUrl(signed('first'), start, start);

  const later = start + minute;
  const otherVersion = signed('other', '0198c1a0-0000-7000-8000-0000000000d2');
  const otherContainer = signed('compliance', '0198c1a0-0000-7000-8000-0000000000d1', 'compliance');
  expect(stableThumbnailUrl(otherVersion, later, later)).toBe(otherVersion);
  expect(stableThumbnailUrl(otherContainer, later, later)).toBe(otherContainer);
  expect(stableThumbnailUrl(signed('again'), later, later)).toBe(signed('first'));
});

test('after a URL is forgotten, the next URL for its blob is handed back as given', () => {
  stableThumbnailUrl(signed('first'), start, start);

  forgetThumbnailUrl(signed('first'));

  const later = start + minute;
  expect(stableThumbnailUrl(signed('second'), later, later)).toBe(signed('second'));
  const laterStill = start + 2 * minute;
  expect(stableThumbnailUrl(signed('third'), laterStill, laterStill)).toBe(signed('second'));
});

test('an entry older than 15 minutes is never handed back, even for an answer received soon after it', () => {
  stableThumbnailUrl(signed('first'), start, start);

  // An answer received 5 minutes after the first, but asked about 16 minutes after it: the first URL has expired.
  expect(stableThumbnailUrl(signed('second'), start + 5 * minute, start + 16 * minute)).toBe(signed('second'));
});

test('a URL that is not absolute is handed back as given and not remembered', () => {
  expect(stableThumbnailUrl('/thumbnail.png?sig=first', start, start)).toBe('/thumbnail.png?sig=first');

  const later = start + minute;
  expect(stableThumbnailUrl('/thumbnail.png?sig=second', later, later)).toBe('/thumbnail.png?sig=second');
});
