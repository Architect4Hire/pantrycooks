/**
 * The account's privacy choices, as exchanged with Identity through the gateway (RP.0.8, AC-05, NF-09). Decoded
 * at the boundary: nothing here is trusted because a response said so.
 *
 * **No answer is a refusal.** A purpose the person has never answered — or answered under an older policy
 * version — arrives as `granted: false` with no `decidedAt`, and `answered` is false until every optional
 * purpose has an answer under the current version. The page never infers consent from silence.
 */

/** The purposes and places the server recognises. The server's own lists, so no page keeps a copy. */
export interface ConsentOptions {
  readonly purposes: readonly string[];
  /** The ones a person decides. `essential` is not among them. */
  readonly optional: readonly string[];
  readonly sources: readonly string[];
}

export interface ConsentDecision {
  readonly purpose: string;
  readonly granted: boolean;
  /** True for `essential`: stated, never offered as a choice. */
  readonly required: boolean;
  readonly decidedAt: string | null;
  readonly source: string | null;
}

export interface Consent {
  readonly policyVersion: number;
  /** Every optional purpose has an answer under `policyVersion`. The banner shows itself while this is false. */
  readonly answered: boolean;
  readonly decisions: readonly ConsentDecision[];
  readonly options: ConsentOptions;
}

/** Where an answer was given, which is part of the proof of consent. */
export type ConsentSource = 'banner' | 'settings';

/** Every optional purpose's answer, together: one left out is refused, not read as a refusal. */
export interface ConsentEdit {
  readonly decisions: readonly { readonly purpose: string; readonly granted: boolean }[];
  readonly source: ConsentSource;
}

/**
 * The policy itself, read without a session: which purposes exist and which version they belong to. The banner
 * needs it to ask a visitor who has no account and to record their answer against the version they were shown.
 */
export interface ConsentPolicy {
  readonly policyVersion: number;
  readonly options: ConsentOptions;
}

/** The codes the banner and the privacy page branch on. The server's own. */
export const ConsentCodes = {
  invalid: 'account.consent.invalid',
} as const;

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

function strings(value: unknown): readonly string[] | null {
  return Array.isArray(value) && value.every((item) => typeof item === 'string') ? (value as string[]) : null;
}

function decodeOptions(value: unknown): ConsentOptions | null {
  const body = record(value);
  if (!body) return null;

  const purposes = strings(body['purposes']);
  const optional = strings(body['optional']);
  const sources = strings(body['sources']);

  return purposes && optional && sources ? { purposes, optional, sources } : null;
}

function decodeDecision(value: unknown): ConsentDecision | null {
  const body = record(value);
  if (!body) return null;

  const { purpose, granted, required, decidedAt, source } = body;
  if (typeof purpose !== 'string' || typeof granted !== 'boolean' || typeof required !== 'boolean') return null;
  if (decidedAt !== null && decidedAt !== undefined && typeof decidedAt !== 'string') return null;
  if (source !== null && source !== undefined && typeof source !== 'string') return null;

  return {
    purpose,
    granted,
    required,
    decidedAt: typeof decidedAt === 'string' ? decidedAt : null,
    source: typeof source === 'string' ? source : null,
  };
}

export function decodePolicy(value: unknown): ConsentPolicy | null {
  const body = record(value);
  if (!body) return null;

  const options = decodeOptions(body['options']);
  const policyVersion = body['policyVersion'];

  return options && typeof policyVersion === 'number' && Number.isInteger(policyVersion)
    ? { policyVersion, options }
    : null;
}

export function decodeConsent(value: unknown): Consent | null {
  const body = record(value);
  if (!body) return null;

  const options = decodeOptions(body['options']);
  const policyVersion = body['policyVersion'];
  const answered = body['answered'];
  const sent = body['decisions'];

  if (!options || typeof policyVersion !== 'number' || !Number.isInteger(policyVersion)) return null;
  if (typeof answered !== 'boolean' || !Array.isArray(sent)) return null;

  const decisions: ConsentDecision[] = [];
  for (const item of sent) {
    const decision = decodeDecision(item);
    if (!decision) return null;
    decisions.push(decision);
  }

  // Every purpose the server says it has, and nothing it does not: a form drawn from a mismatched pair would
  // show a choice the server will refuse, or quietly leave one out.
  const named = decisions.map((decision) => decision.purpose);
  if (named.length !== options.purposes.length || options.purposes.some((purpose) => !named.includes(purpose))) {
    return null;
  }

  return { policyVersion, answered, decisions, options };
}
