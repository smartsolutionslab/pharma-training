# 0063: The primary colour is a softer blue

**Status:** Accepted. Amends the colour scheme's ADR (`docs/adr/fabric/frontend-color-scheme-blue.md`) for the primary colour.

## Context

The colour scheme `blue` (`fabric.yaml`, `frontend.color-scheme`) paints the primary colour in shadcn/ui's blue, `#1447e6` in the light palette. Beside the brand's turquoise and the page's blue-to-turquoise backdrop, that royal blue reads as too hard. The owner wants it to stay blue but softer, leaning towards the turquoise. The scheme offers only blue, green and orange, and its colours are not edited by hand, so a different blue is a decision of the project's own.

Four softer blues were compared on the start page's elements on white and on the backdrop. The owner chose `#0074bf`.

## Decision

- **The primary colour is `#0074bf`:**
  - light: `oklch(0.545 0.145 247.506)`, the sidebar's active item included;
  - dark: `oklch(0.72 0.125 245)`, the same hue, lighter for the dark background.
- **A primary button's lighter states take a darker token, not a translucent primary:** `--primary-hover` is `oklch(0.49 0.135 247.5)` light and `oklch(0.67 0.12 245)` dark.
  - In the app, only hover changes a primary button's background, so only hover takes it (`hover:bg-primary-hover`). Focus and press keep the opaque `--primary` at 4.55:1, which `contrast.test.ts` checks as the resting button, and focus shows the ring.
  - The login theme's hover, focus and press all change the background (PatternFly's), so all three take it.
  - The softer blue has less headroom than the scheme's: `hover:bg-primary/90` let a tenth of the white surface through, to about 3.8:1 under the button's text, below AA. With the darker token it is 5.7:1 light and 5.0:1 dark, and `contrast.test.ts` checks that pair too.
- **A link on the sidebar takes `--sidebar-link`:** `oklch(0.49 0.135 247.5)` light, the primary itself dark. The sidebar's glass lets the page's blue-to-turquoise backdrop through, and over it the softer primary as text falls to about 4.1:1. `contrast.test.ts` checks the sidebar's links over each of the backdrop's colours, and they reach 5.2:1 or more.
- **The focus rings follow the same hue:** the primary itself light, `oklch(0.65 0.14 247)` dark.
  - Amended for #748 (fabric 0.15.0), decided by the owner on 2026-12-29 ([comment](https://github.com/smartsolutionslab/pharma-training/issues/748#issuecomment-8194730374)): the light ring was `oklch(0.6 0.15 247)`. On a phone the sidebar lies over the dimmed page, where that had 2.6:1; WCAG 2.2 (1.4.11) asks 3:1, and `contrast.test.ts` now measures it there. The primary has 3.3:1. The generator does the same for its green and orange schemes.
- **What stays the scheme's:** the primary colour's foreground and the charts' blues.
- **Keycloak's login theme takes the same values** (`src/AppHost/keycloak/themes/pharma-training/login/resources/css/pharma-training.css`), as it takes every palette value (`loginTheme.test.ts`).
- **Every pair still meets WCAG AA** (`contrast.test.ts`):
  - light: white on the primary 4.55:1, the primary as text on white 4.96:1;
  - dark: the foreground on the primary about 6:1.
  - on hover: 5.7:1 light, 5.0:1 dark.
- **`fabric.yaml` still records `blue`.** `src/theme/primary.test.ts` holds these values, so a `fabric change` or `fabric upgrade` that repaints the palettes fails the tests until they are put back.

## Consequences

- A merge from `fabric change` or `fabric upgrade` must keep these five tokens per palette (`--primary-hover` among them) and Button's hover class (and the login theme's), not the scheme's. Button's `hover:bg-primary/90` must not come back.
- Another primary colour is a change of this decision, not a hand edit.
