import { ActivatedRoute, Router } from '@angular/router';

/** What an account email's link carries in its fragment: `#email=…&token=…`. */
export interface AccountLink {
  readonly email: string;
  readonly token: string;
}

/**
 * Reads the link's fragment, then takes it out of the address bar and the history, so the token is not left where
 * the next person at the screen, or a shared screenshot, could find it. The fragment never reached a server: the
 * browser does not send it.
 */
export function takeAccountLink(route: ActivatedRoute, router: Router): AccountLink | null {
  const fragment = route.snapshot.fragment;
  if (!fragment) return null;

  void router.navigate([], { relativeTo: route, replaceUrl: true, queryParamsHandling: 'preserve' });

  const values = new URLSearchParams(fragment);
  const email = values.get('email')?.trim() ?? '';
  const token = values.get('token')?.trim() ?? '';
  return email && token ? { email, token } : null;
}
