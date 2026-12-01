# 0050: Keycloak's login pages wear the app's theme

**Status:** Accepted (the owner kept the defaults of the spec on #502, 2026-12-01). Builds on ADR 0005 (Keycloak's published image, the realm imported once, the auth proxy) and ADR 0007 (Keycloak's pages are Keycloak's own UI).

## Context

- Signing in leaves the app for Keycloak's pages (login, register in run mode, set a new password, verify email, info and error pages), which wore Keycloak's stock `keycloak.v2` look: its background image, its logo text, PatternFly's Red Hat fonts and blues. The app around them is shadcn-vue on slate in the blue scheme, Inter, a blue-to-turquoise backdrop, opaque cards.
- Keycloak serves those pages from its own origin (behind the auth proxy when published), so it cannot load the app's stylesheet, font or logo; whatever it shows must be in Keycloak.
- `keycloak.v2`'s template puts the realm's `displayNameHtml` in a header outside the card, on the background, in uppercase light text. Text on a gradient is text axe cannot compute contrast for.
- Keycloak imports `realm.json` once, on its first start; an existing realm is changed with `kcadm.sh` by an administrator with a one-time code (ADR 0005, ADR 0040, ADR 0041).

## Decision

- **A login theme of the project's own, `pharma-training`, extends `keycloak.v2`** (`parent=keycloak.v2`): no template, no message is overridden, so every text, field label, button and flow stays Keycloak's, and Keycloak's pages stay English (ADR 0007; turning on German there is a change of its own). It adds one stylesheet after `keycloak.v2`'s, which maps PatternFly's variables onto the app's tokens, and the app's tile as logo and favicon.
- **One source for both modes, in the published image's build context:** `src/AppHost/keycloak/themes/pharma-training/login`. Run mode bind-mounts it read-only beside the realms (`start-dev` serves it uncached); the published image copies it after the built `/opt/keycloak`. A directory theme needs no `kc.sh build`, so the build, the base image and its digest stay. The auth proxy needs no route: every theme file is under `/resources/**`, which it already forwards.
- **The realm `pharma-training` names it** (`loginTheme` in both realm files); no server-wide default (`--spi-theme--default`, `KC_SPI_THEME_*`), which would dress the master realm and the admin console too. `AppHostKeycloakTests` holds both.
- **The tokens are copies, held equal by a test.** The theme's `:root` and `:root.pf-v5-theme-dark` give `--primary`, `--card`, `--ring` and the others exactly `web/app/src/index.css`'s values; `web/app/src/theme/loginTheme.test.ts` fails, naming the token, when they drift (a `fabric change` of the colour scheme repaints `index.css` alone). The same test keeps the Inter Variable files and faces equal to `@fontsource-variable/inter`'s (latin and latin-ext; never from a font host) and the logo equal to `web/app/public/favicon.svg`. Dark keys on `pf-v5-theme-dark`, the class `keycloak.v2` sets while the system is dark and which switches PatternFly's own palette, so the two never disagree.
- **No text on the backdrop:** the header with the tile and the name is the top of the one opaque card, the form its bottom. No glass, which the app keeps for navigation and floating surfaces.
- **`displayNameHtml`, not `displayName`:** "Pharma Training" shows in the login header alone; the page titles and every email keep their text.
- **Realms imported before this change are updated by the runbook** (README, "What to check after the first deploy", check 15): `./kcadm.sh update realms/pharma-training -s loginTheme=pharma-training -s 'displayNameHtml=Pharma Training'` by an administrator with a one-time code. No start-up job does it: that would need an administrator's credential at every start, which ADR 0005 keeps to a person.

## Consequences

- The login pages follow the app's palette, font and logo, light and dark by the system's setting. The app's own theme choice lives on the app's origin and cannot reach Keycloak's: a user who picked dark in the app on a light system sees a light login page.
- A Keycloak upgrade (`KeycloakPublishing.Tag`) may rename the selectors the stylesheet relies on; `web/app/e2e/login-theme.spec.ts` checks the computed colours, the font and axe's contrast in a browser and fails when one stops matching.
- A new logo, font version or colour scheme means copying the file or value into the theme; the tests say which. The favicon is rendered from the logo once (the tool is named in `theme.properties`) and rendered again after the logo changes.
- Staging's and production's realms keep the stock look until an administrator runs check 15; local volumes until they are removed or updated (README, "Run locally").
- Self-service password reset stays off; once turned on, its page wears the theme without further work.
