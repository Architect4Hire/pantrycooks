import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { SessionService } from '../services/session.service';

/** Where a signed-out visitor is sent, and where a signed-in one starts. Relative to the app's `/app/` base. */
export const SIGN_IN_PATH = '/account/sign-in';
export const START_PATH = '/';

/**
 * A page that needs a session. Anyone else goes to sign in, carrying the page they asked for so they come back to
 * it; a check that failed sends them too, with the reason for the sign-in page to say.
 */
export const signedInGuard: CanActivateFn = async (_route, state) => {
  const session = inject(SessionService);
  const router = inject(Router);

  await session.ensureChecked();
  const now = session.session();
  if (now.status === 'signed-in') return true;

  return router.createUrlTree([SIGN_IN_PATH], {
    queryParams: { returnUrl: state.url, ...(now.status === 'degraded' ? { reason: 'degraded' } : {}) },
  });
};

/**
 * A page for someone not yet signed in — sign in, sign up. Someone who is goes to the start instead. A check that
 * failed shows the page: it needs no session, and trapping the visitor helps nobody.
 */
export const signedOutGuard: CanActivateFn = async () => {
  const session = inject(SessionService);
  const router = inject(Router);

  await session.ensureChecked();
  return session.session().status === 'signed-in' ? router.createUrlTree([START_PATH]) : true;
};

/** A path inside the app, of ordinary path characters, with an optional query and fragment. Nothing else is followed. */
const RETURN_PATH = /^\/(?!\/)[A-Za-z0-9\-._~/%]*(?:\?[^#\s]*)?(?:#\S*)?$/;

/**
 * A `returnUrl` this app may go to: an allowlisted path inside it (never another site, never a scheme, never a
 * backslash), and never back into the account pages it came from. The router's URLs are relative to the app's
 * `/app/` base, so `/account/` is those pages.
 */
export function safeReturnUrl(value: string | null): string {
  return value && RETURN_PATH.test(value) && !value.startsWith('/account/') ? value : START_PATH;
}
