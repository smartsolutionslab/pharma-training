# 0063: The primary colour is a softer blue

**Status:** Accepted. Amends the colour scheme's ADR (`docs/adr/fabric/frontend-color-scheme-blue.md`) for the primary colour.

## Context

The colour scheme `blue` (`fabric.yaml`, `frontend.color-scheme`) paints the primary colour in shadcn/ui's blue, `#1447e6` in the light palette. Beside the brand's turquoise and the page's blue-to-turquoise backdrop, that royal blue reads as too hard. The owner wants it to stay blue but softer, leaning towards the turquoise. The scheme offers only blue, green and orange, and its colours are not edited by hand, so a different blue is a decision of the project's own.

Four softer blues were compared on the start page's elements on white and on the backdrop. The owner chose `#0074bf`.

## Decision

- **The primary colour is `#0074bf`:**
  - light: `oklch(0.545 0.145 247.506)`, the sidebar's active item included;
  - dark: `oklch(0.72 0.125 245)`, the same hue, lighter for the dark background.
- **The focus rings follow the same hue:** `oklch(0.6 0.15 247)` light, `oklch(0.65 0.14 247)` dark.
- **What stays the scheme's:** the primary colour's foreground and the charts' blues.
- **Keycloak's login theme takes the same values** (`src/AppHost/keycloak/themes/pharma-training/login/resources/css/pharma-training.css`), as it takes every palette value (`loginTheme.test.ts`).
- **Every pair still meets WCAG AA** (`contrast.test.ts`):
  - light: white on the primary 4.55:1, the primary as text on white 4.96:1;
  - dark: the foreground on the primary about 6:1.
- **`fabric.yaml` still records `blue`.** `src/theme/primary.test.ts` holds these values, so a `fabric change` or `fabric upgrade` that repaints the palettes fails the tests until they are put back.

## Consequences

- A merge from `fabric change` or `fabric upgrade` must keep these four tokens per palette (and the login theme's), not the scheme's.
- Another primary colour is a change of this decision, not a hand edit.
