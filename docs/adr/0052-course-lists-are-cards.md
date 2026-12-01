# 0052: Course lists are cards, not DataTable

**Status:** Accepted (#504). Amends nothing; narrows the fabric rule "Lists of records use `DataTable`"
(`docs/adr/fabric/`, `frontend-data-grid-tanstack-table`) for the lists of courses a person chooses or starts. Relies
on ADR 0051 (a course version's description and thumbnail).

## Context

- #504 asks for the course lists to show each course's picture and description (ADR 0051), as cards.
- AGENTS.md says lists of records use `DataTable`. A table row cannot show a picture and a description of a few lines
  and stay readable; the number of courses per page is small; there is nothing to sort or compare column by column.
  My courses already left `DataTable` in #38 (Q3), for a list of items.
- Every answer signs its thumbnail URLs anew, valid 15 minutes (ADR 0051), so a refetch changes every image's `src`
  and the browser downloads every image again (#509's review, N4).

## Decision

- **Scope.** The lists whose rows are courses a person chooses or starts are grids of cards: the Catalog page
  (`/catalog`), the course step of assigning (`/compliance/assign`) and My courses (`/learning`). Every other list keeps
  `DataTable`: the team matrix, members, certificates, the editorial inbox, the learners step.
- **One card and one grid**, shared by the three surfaces (`src/components/course/`): `CourseCard` (shadcn-vue's
  `Card`, opaque, the first elevation) with the thumbnail, the title as a level-3 heading, the description as plain
  text clipped to three lines only to the eye, and the surface's meta and actions; `CourseCardGrid`, a list laid out by
  its container's width (one column, then two, three and four).
- **What the grid keeps from `DataTable`:** skeletons while the first page loads, an `EmptyState`, the "Einträge x–y
  von n" summary as the list's description, Previous and Next, `aria-busy` while another page loads. **What it gives
  up:** the density toggle, the Columns control, the sticky header and sorting.
- **Thumbnails are decorative** (`alt=""`) next to the title, which names the card; a course without a picture, or
  whose picture fails to load, shows a placeholder in the brand's gradient with the logo's mark, hidden from screen
  readers. No whole-card link: a card holds an action of its own, named after the course.
- **Thumbnail URLs across refetches.** The lists keep their freshness (the default `staleTime` with refetch on mount
  and focus, which satisfies ADR 0051's "under 15 minutes, or refetch on focus"); none of them sets a `staleTime` of
  15 minutes or more. A memo in memory (`thumbnailUrls.ts`, never `localStorage`: a URL is a bearer credential) keyed by
  the URL without its query (the blob, stable per version) hands back the first URL it was given for 10 minutes from
  the answer that carried it, then takes the new one, 5 minutes before the first expires. Entries older than 15
  minutes are dropped. An image that fails forgets its URL, so the next answer's URL is used.

## Consequences

- The three lists cannot be sorted or narrowed to columns; a future need for that is a decision of its own.
- A page left open for more than 15 minutes shows the placeholder for an image that failed until the next refetch (on
  focus or remount) brings a fresh URL.
- Signing on the server in fixed time buckets would fix N4 for every client; it is not needed for this and may follow.
