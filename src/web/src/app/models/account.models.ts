/**
 * The account and session shapes the browser exchanges with the gateway (RP.0.5): the gateway's own session routes
 * (`/bff/…`) and Identity's account routes (`/api/v1/account/…`). Decoded at the boundary; nothing here is trusted
 * because a response said so.
 */

/** What the browser may know about its session: never a token, an id or a security stamp. */
export interface SessionResponse {
  readonly authenticated: boolean;
  readonly displayName: string | null;
}

export interface SignInResponse {
  readonly authenticated: boolean;
  readonly displayName: string;
  readonly requestToken: string;
}

/** The signed-in account, as it may see itself. */
export interface Account {
  readonly email: string;
  readonly displayName: string;
  readonly roles: readonly string[];
}

/**
 * A refusal, decoded from the server's `ProblemDetails`: its stable `code`, the sentence to show, the fields it is
 * about (keyed as the request named them), and the retry advice. `network.unavailable` is the browser's own word
 * for a request that got no answer at all.
 */
export interface Problem {
  readonly status: number;
  readonly code: string;
  readonly title: string;
  readonly fieldErrors: Readonly<Record<string, readonly string[]>>;
  readonly retry: 'none' | 'reread' | 'same' | 'later';
}

export type Outcome<T> = { readonly ok: true; readonly value: T } | { readonly ok: false; readonly problem: Problem };

/** The codes a page branches on. The server's own; renaming one there is a breaking change. */
export const AccountCodes = {
  signInFailed: 'account.signin.failed',
  signInEmailUnconfirmed: 'account.signin.email_unconfirmed',
  signInUnavailable: 'session.signin.unavailable',
  confirmationInvalidToken: 'account.email_confirmation.invalid_token',
  resetInvalidToken: 'account.password_reset.invalid_token',
  antiforgeryInvalid: 'antiforgery.invalid',
  networkUnavailable: 'network.unavailable',
  rateLimited: 'rate_limited',
} as const;

const RETRY = new Set(['none', 'reread', 'same', 'later']);

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

export function decodeSession(value: unknown): SessionResponse | null {
  const body = record(value);
  if (!body || typeof body['authenticated'] !== 'boolean') return null;
  const displayName = body['displayName'];
  if (displayName !== null && displayName !== undefined && typeof displayName !== 'string') return null;
  return { authenticated: body['authenticated'], displayName: displayName ?? null };
}

export function decodeSignIn(value: unknown): SignInResponse | null {
  const body = record(value);
  if (!body || body['authenticated'] !== true) return null;
  const displayName = body['displayName'];
  const requestToken = body['requestToken'];
  return typeof displayName === 'string' && typeof requestToken === 'string' && requestToken.length > 0
    ? { authenticated: true, displayName, requestToken }
    : null;
}

export function decodeAccount(value: unknown): Account | null {
  const body = record(value);
  if (!body) return null;
  const { email, displayName, roles } = body;
  return typeof email === 'string' &&
    typeof displayName === 'string' &&
    Array.isArray(roles) &&
    roles.every((role) => typeof role === 'string')
    ? { email, displayName, roles: roles as string[] }
    : null;
}

export function decodeRequestToken(value: unknown): string | null {
  const token = record(value)?.['requestToken'];
  return typeof token === 'string' && token.length > 0 ? token : null;
}

/** A problem from an HTTP error's status and body; whatever the body lacks is filled from the status. */
export function decodeProblem(status: number, body: unknown): Problem {
  const problem = record(body);
  const code =
    typeof problem?.['code'] === 'string' ? problem['code'] : status === 429 ? AccountCodes.rateLimited : 'unknown';
  const title =
    typeof problem?.['title'] === 'string' && problem['title'].length > 0
      ? problem['title']
      : status === 429
        ? 'Too many tries. Wait a minute, then try again.'
        : 'Something went wrong. Try again in a moment.';
  const retry = typeof problem?.['retry'] === 'string' && RETRY.has(problem['retry']) ? problem['retry'] : 'none';

  const fieldErrors: Record<string, readonly string[]> = {};
  const errors = record(problem?.['errors']);
  for (const [field, messages] of Object.entries(errors ?? {})) {
    if (Array.isArray(messages)) {
      const words = messages.filter((message): message is string => typeof message === 'string');
      if (words.length > 0) fieldErrors[field] = words;
    }
  }

  return { status, code, title, fieldErrors, retry: retry as Problem['retry'] };
}

/** The browser's own problem for a request that got no answer. */
export const NO_ANSWER: Problem = {
  status: 0,
  code: AccountCodes.networkUnavailable,
  title: 'PantryCooks could not be reached. Check your connection and try again.',
  fieldErrors: {},
  retry: 'later',
};
