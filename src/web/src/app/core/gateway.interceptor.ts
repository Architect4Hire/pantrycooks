import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';

import { AccountCodes } from '../models/account.models';
import { AntiforgeryService } from '../services/antiforgery.service';

const SAFE_METHODS = new Set(['GET', 'HEAD', 'OPTIONS', 'TRACE']);

/** The header the gateway reads the request token from. */
export const ANTIFORGERY_HEADER = 'X-XSRF-TOKEN';

/**
 * A request to the gateway's own routes: a root-relative `/bff/…` or `/api/…` path, which is the page's own origin
 * because the gateway serves the page. An absolute URL is never one, so no token leaves for another host.
 */
function toGateway(request: HttpRequest<unknown>): boolean {
  return /^\/(bff|api)\//.test(request.url);
}

/**
 * Every unsafe request to the gateway carries the request token (`.claude/rules/auth.md`, "Browser session"). If
 * the gateway refuses it — the session it was bound to has changed, say — the token is fetched again and the request
 * sent once more; a second refusal is the page's to show.
 */
export const gatewayInterceptor: HttpInterceptorFn = (request, next) => {
  if (!toGateway(request) || SAFE_METHODS.has(request.method)) return next(request);

  const antiforgery = inject(AntiforgeryService);
  const send = () =>
    from(antiforgery.getToken()).pipe(
      switchMap((token) => next(request.clone({ setHeaders: { [ANTIFORGERY_HEADER]: token } }))),
    );

  return send().pipe(
    catchError((error: unknown) => {
      const refusedToken =
        error instanceof HttpErrorResponse &&
        error.status === 400 &&
        (error.error as Record<string, unknown> | null)?.['code'] === AccountCodes.antiforgeryInvalid;
      if (!refusedToken) return throwError(() => error);

      antiforgery.invalidate();
      return send();
    }),
  );
};
