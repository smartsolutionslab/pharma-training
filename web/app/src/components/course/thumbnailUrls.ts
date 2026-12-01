// Every answer signs its thumbnail URLs anew (ADR 0051: valid 15 minutes), so a refetch would change every card's src
// and the browser would download every image again. This memo hands back the first URL it was given for a blob (the URL
// without its query, stable per version) for 10 minutes from the answer that carried it, then takes the new one. It
// lives in memory only: a signed URL is a bearer credential, never stored. Entries older than 15 minutes are dropped.

const minute = 60_000;
const ReuseFor = 10 * minute;
const ExpiresAfter = 15 * minute;

interface Remembered {
  url: string;
  receivedAt: number;
}

const remembered = new Map<string, Remembered>();

/** The blob a URL names: its origin and path, without the signature; none for a URL that is not absolute. */
function blobOf(url: string): string | undefined {
  try {
    const parsed = new URL(url);
    return parsed.origin + parsed.pathname;
  } catch {
    return undefined;
  }
}

function dropExpired(now: number) {
  for (const [blob, entry] of remembered) {
    if (now - entry.receivedAt >= ExpiresAfter) {
      remembered.delete(blob);
    }
  }
}

/** The URL to show for a thumbnail an answer received at `receivedAt` carries, asked at `now`. */
export function stableThumbnailUrl(url: string | null, receivedAt: number, now: number): string | null {
  if (url === null) {
    return null;
  }
  const blob = blobOf(url);
  if (blob === undefined) {
    return url;
  }
  dropExpired(now);
  const entry = remembered.get(blob);
  if (entry !== undefined && receivedAt - entry.receivedAt < ReuseFor) {
    return entry.url;
  }
  remembered.set(blob, { url, receivedAt });
  return url;
}

/** Forgets the URL remembered for the blob a URL names, after its image failed to load. */
export function forgetThumbnailUrl(url: string) {
  const blob = blobOf(url);
  if (blob !== undefined) {
    remembered.delete(blob);
  }
}

/** Forgets every remembered URL (tests). */
export function resetThumbnailUrls() {
  remembered.clear();
}
