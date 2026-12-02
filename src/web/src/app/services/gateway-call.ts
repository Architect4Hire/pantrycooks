import { HttpErrorResponse } from '@angular/common/http';
import { Observable, firstValueFrom } from 'rxjs';

import { NO_ANSWER, Outcome, decodeProblem } from '../models/account.models';

/**
 * One request to the gateway as an `Outcome`: the decoded value, or the problem the server (or the network) gave.
 * An answer that cannot be decoded is a problem too, never a value the page trusts.
 */
export async function call<T>(request: Observable<unknown>, decode: (body: unknown) => T | null): Promise<Outcome<T>> {
  try {
    const value = decode(await firstValueFrom(request));
    return value === null
      ? {
          ok: false,
          problem: {
            ...NO_ANSWER,
            code: 'response.malformed',
            title: 'PantryCooks answered in a way this page does not understand. Reload and try again.',
          },
        }
      : { ok: true, value };
  } catch (error) {
    if (error instanceof HttpErrorResponse && error.status > 0) {
      return { ok: false, problem: decodeProblem(error.status, error.error) };
    }
    return { ok: false, problem: NO_ANSWER };
  }
}

/** For a request whose answer the page reads nothing from beyond its success. */
export const anyBody = (): true => true;
