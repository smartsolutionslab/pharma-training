import type { User, UserManager } from 'oidc-client-ts';
import { computed, type ComputedRef, inject, type InjectionKey, shallowRef } from 'vue';
import { renewThrough, signInAgainThrough } from './reauthorize';

/** What the app needs of oidc-client-ts's UserManager; tests hand createAuth a fake of it. */
export type AuthClient = Pick<
  UserManager,
  'getUser' | 'signinCallback' | 'signinRedirect' | 'signoutRedirect' | 'signinSilent'
> & {
  events: Pick<
    UserManager['events'],
    'addUserLoaded' | 'addUserUnloaded' | 'addAccessTokenExpired' | 'addSilentRenewError'
  >;
};

/** The signed-in user and the two ways out of and into the app; read it with useAuth(). */
export interface Auth {
  user: ComputedRef<User | null>;
  isAuthenticated: ComputedRef<boolean>;
  isLoading: ComputedRef<boolean>;
  error: ComputedRef<Error | null>;
  /** The redirect under way, until the browser leaves for the identity provider. */
  activeNavigator: ComputedRef<'signinRedirect' | 'signoutRedirect' | null>;
  signinRedirect: () => Promise<void>;
  signoutRedirect: () => Promise<void>;
  /**
   * The page a sign-in that has just completed left, to be shown now: a path of this app, or null. SignedIn has the
   * router show it; without a router the address already names it. Optional for fakes that start signed in.
   */
  returnPath?: ComputedRef<string | null>;
}

export const authKey: InjectionKey<Auth> = Symbol('auth');

/** Whether the address is the identity provider's answer: ?code=...&state=... or ?error=...&state=.... */
function hasAuthParams(): boolean {
  const parameters = new URLSearchParams(window.location.search);
  return (parameters.has('code') || parameters.has('error')) && parameters.has('state');
}

/**
 * The page to come back to, as the sign-in request's state carried it there and back. It returns through the address,
 * so only a path of this app counts: never another host's (`//host`, a backslash, an absolute URL) or a non-path.
 */
export function returnPathOf(state: unknown): string | null {
  if (typeof state !== 'string' || !state.startsWith('/') || state.startsWith('//') || state.includes('\\')) {
    return null;
  }
  try {
    const url = new URL(state, window.location.origin);
    return url.origin === window.location.origin ? url.pathname : null;
  } catch {
    return null;
  }
}

const asError = (failure: unknown) => (failure instanceof Error ? failure : new Error(String(failure)));

/**
 * Reads the stored user, or completes a sign-in when the identity provider has just answered, and follows the client
 * from then on: a silent renewal, a sign-out, an access token that expired (the user must sign in again) and a renewal
 * or redirect that failed (shown as the error). Created once, by src/providers/auth.ts.
 */
export function createAuth(client: AuthClient): Auth {
  const user = shallowRef<User | null>(null);
  const isLoading = shallowRef(true);
  const error = shallowRef<Error | null>(null);
  const activeNavigator = shallowRef<'signinRedirect' | 'signoutRedirect' | null>(null);
  const returnPath = shallowRef<string | null>(null);

  client.events.addUserLoaded((loaded) => {
    user.value = loaded;
  });
  client.events.addUserUnloaded(() => {
    user.value = null;
  });
  // User.expired follows the clock, which no computed sees; the expiry is an event instead.
  client.events.addAccessTokenExpired(() => {
    user.value = null;
  });
  client.events.addSilentRenewError((failure) => {
    error.value = failure;
  });

  // A redirect that cannot start (the identity provider unreachable, say) is shown, never left to reject unseen. While
  // one is under way no other starts: signing out unloads the user before it leaves, which must not start a sign-in,
  // and the requests the host refused at once (src/auth/reauthorize.ts) start one sign-in.
  // A sign-in comes back to the app's origin, the one address the published realm accepts (#601), and the page it left
  // travels in the request's state (url_state), without its query and fragment: those never travel to the identity
  // provider (an invitation link's token is in the fragment).
  const redirect = async (navigator: 'signinRedirect' | 'signoutRedirect') => {
    if (activeNavigator.value !== null) {
      return;
    }
    activeNavigator.value = navigator;
    try {
      if (navigator === 'signinRedirect') {
        await client.signinRedirect({ redirect_uri: window.location.origin, url_state: window.location.pathname });
      } else {
        await client.signoutRedirect();
      }
    } catch (failure) {
      activeNavigator.value = null;
      error.value = asError(failure);
    }
  };

  // When the host refuses a token (src/auth/reauthorize.ts), the API client renews through the client, whose new user
  // arrives as userLoaded and re-arms the expiry, and failing that signs in again here.
  renewThrough(client);
  signInAgainThrough(() => void redirect('signinRedirect'));

  const load = async () => {
    try {
      if (hasAuthParams()) {
        const signedIn = (await client.signinCallback()) ?? null;
        // Drop ?code=...&state=... from the address once the sign-in has completed, and name the page it left. The
        // address is absolute and of this origin: a path starting with `//` would otherwise be read as another host's,
        // which replaceState refuses.
        const page = returnPathOf(signedIn?.url_state);
        window.history.replaceState({}, document.title, window.location.origin + (page ?? window.location.pathname));
        returnPath.value = page;
        user.value = signedIn;
      } else {
        user.value = await client.getUser();
      }
    } catch (failure) {
      error.value = asError(failure);
    } finally {
      isLoading.value = false;
    }
  };
  void load();

  return {
    user: computed(() => user.value),
    isAuthenticated: computed(() => user.value !== null && !user.value.expired),
    isLoading: computed(() => isLoading.value),
    error: computed(() => error.value),
    activeNavigator: computed(() => activeNavigator.value),
    returnPath: computed(() => returnPath.value),
    signinRedirect: () => redirect('signinRedirect'),
    signoutRedirect: () => redirect('signoutRedirect'),
  };
}

/** The signed-in user and sign-in state; never parse tokens yourself. */
export function useAuth(): Auth {
  const auth = inject(authKey);
  if (auth === undefined) {
    throw new Error('useAuth() needs withAuth (src/providers/auth.ts) installed in the app.');
  }
  return auth;
}
