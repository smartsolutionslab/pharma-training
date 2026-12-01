import type { Component } from 'vue';
import type { NavigationGuardWithThis } from 'vue-router';
import type { MessageKey } from '@/i18n';

/**
 * Who a page is for (docs/domain/README.md, "Vue-Seiten"): a member of the chosen pharmacy, a member who may manage it
 * (manage members or assign courses), the realm role editor, whatever the pharmacy, every signed-in user, with or
 * without a pharmacy or a role, or anyone, signed in or not (only an entry page may be public: a certificate's QR code
 * opens /verify/:code).
 */
export type Audience = 'employee' | 'manager' | 'editor' | 'signed-in' | 'public';

/**
 * A page of the app: its address segment, its title's key in the catalogs (shown in the language of the moment in the
 * sidebar, the breadcrumbs and the palette) and audience.
 */
export interface ModulePage {
  /** One segment: below the module for a module's page, the module's own for the module. */
  path: string;
  /** modules.<module>.title for a module, modules.<module>.pages.<page>.title for a page below it. */
  titleKey: MessageKey;
  /** Who the page is for; the shell shows it to them only. Hiding is a convenience: the backend's policies decide. */
  audience: Audience;
  component: Component;
}

/**
 * A page below a module that is reached from another page, not from the navigation: its address may hold parameters
 * (`versions/:id`), and it is listed neither in the sidebar nor in the palette. The breadcrumbs name it by its title.
 */
export interface ModuleDetail {
  /** Below the module, one or more segments; a segment `:name` is a parameter matching any one segment. */
  path: string;
  /** modules.<module>.details.<detail>.title. */
  titleKey: MessageKey;
  /** Who the page is for, whatever its module's audience; the shell shows it to them only. */
  audience: Audience;
  component: Component;
}

/**
 * A page a link from outside the app opens (an e-mail's link), at an address of its own outside its module's: it is
 * listed neither in the sidebar nor in the palette, and the breadcrumbs name it by its title after Home.
 */
export interface ModuleEntry {
  /** The absolute address, `/invitations/accept`; no module need own its first segment. */
  path: string;
  /** modules.<module>.entries.<entry>.title. */
  titleKey: MessageKey;
  /** Who the page is for, whatever its module's audience; the shell shows it to them only. */
  audience: Audience;
  component: Component;
  /** Runs before the page is entered, as a route's beforeEnter: to read what the link carries, and take it out. */
  beforeEnter?: NavigationGuardWithThis<undefined>;
}

/** What every module's route declares, whether it has a page of its own or its address redirects. */
interface ModuleRouteBase {
  /** The module's own segment, /<module>. */
  path: string;
  /** modules.<module>.title. */
  titleKey: MessageKey;
  /** Who the module is for; the shell shows it to them only. Hiding is a convenience: the backend's policies decide. */
  audience: Audience;
  /** The module's pages below its own, at /<module>/<page>; each is governed by its own audience. */
  pages?: ModulePage[];
  /** The module's detail pages, at /<module>/<detail's path>; each is governed by its own audience. */
  details?: ModuleDetail[];
  /** The module's entry pages, each at its own absolute address and governed by its own audience. */
  entries?: ModuleEntry[];
}

/** A module with a page of its own at /<module>, listed in the sidebar and the palette, and named in the breadcrumbs. */
interface ListedModuleRoute extends ModuleRouteBase {
  component: Component;
  /** Absent or true: the module is listed. */
  listed?: true;
  /** Never with a page of its own. */
  redirect?: never;
}

/**
 * A module routable without a navigation entry: its pages, details and entries are in the router under their own
 * audiences, but the sidebar and the palette do not list the module, and the breadcrumbs give it no crumb of its own.
 * It has no page of its own: its address, /<module>, redirects to `redirect`, an absolute address.
 */
interface UnlistedModuleRoute extends ModuleRouteBase {
  listed: false;
  /** Where /<module> leads, an absolute address (`/learning`). */
  redirect: string;
  /** Never: the module has no page of its own. */
  component?: never;
}

/** What src/modules/<module>/routes.ts exports as `route`; the app finds every module's file by itself (no list to edit). */
export type ModuleRoute = ListedModuleRoute | UnlistedModuleRoute;

export const moduleRoutes = Object.values(
  import.meta.glob<ModuleRoute>('./*/routes.ts', { eager: true, import: 'route' }),
);
