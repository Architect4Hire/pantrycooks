/**
 * Consent and data rights (RP.0.8, NF-09), as Identity's routes exchange them: the consent policy anyone may read
 * (`/api/v1/account/consent-policy`), the account's answers (`/api/v1/me/consent`), its data exports
 * (`/api/v1/me/data-exports`) and its deletion (`/api/v1/account/deletions`). Decoded at the boundary.
 */

/** Where a purpose is asked: the banner on every page, or the preferences page. */
export type ConsentAskedBy = 'banner' | 'preferences';

/** Where a decision was made, as the record keeps it. */
export type ConsentSource = 'banner' | 'settings' | 'visit' | 'preferences';

export type ConsentState = 'unset' | 'granted' | 'denied';

/** One thing PantryCooks asks consent for, in the server's own words and the version of them. */
export interface ConsentPurpose {
  readonly key: string;
  readonly version: number;
  readonly askedBy: ConsentAskedBy;
  readonly label: string;
  readonly description: string;
}

export interface ConsentPolicy {
  readonly purposes: readonly ConsentPurpose[];
}

export interface ConsentPurposeState {
  readonly purpose: string;
  readonly version: number;
  readonly state: ConsentState;
  /** ISO 8601; null while unset. */
  readonly decidedAt: string | null;
}

export interface AccountConsent {
  readonly purposes: readonly ConsentPurposeState[];
}

export interface ConsentDecision {
  readonly purpose: string;
  readonly version: number;
  readonly granted: boolean;
}

/** The purpose keys the browser itself branches on. The server's own; renaming one there is a breaking change. */
export const ConsentPurposeKeys = {
  analytics: 'analytics',
  sensitivePreferences: 'sensitive-preferences',
} as const;

export type DataExportStatus = 'pending' | 'ready' | 'expired';

/** A data export: an operation whose archive is downloaded while it is `ready`. */
export interface DataExport {
  readonly id: string;
  readonly status: DataExportStatus;
  /** ISO 8601. */
  readonly requestedAt: string;
  /** ISO 8601. */
  readonly expiresAt: string;
}

/** The codes a page branches on. The server's own; renaming one there is a breaking change. */
export const DataRightsCodes = {
  consentOutdated: 'account.consent.outdated.conflict',
  consentRequired: 'account.preferences.consent_required',
  exportExpired: 'account.data_export.gone',
  deletionInvalid: 'account.deletion.invalid',
} as const;

/** Where an export's archive is downloaded from: a plain link, so the browser saves the file itself. */
export const archiveUrl = (exportId: string) => `/api/v1/me/data-exports/${encodeURIComponent(exportId)}/archive`;

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const wholeNumber = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value);
const ASKED_BY = new Set<unknown>(['banner', 'preferences']);
const STATES = new Set<unknown>(['unset', 'granted', 'denied']);
const EXPORT_STATUSES = new Set<unknown>(['pending', 'ready', 'expired']);

export function decodeConsentPolicy(value: unknown): ConsentPolicy | null {
  const purposes = record(value)?.['purposes'];
  if (!Array.isArray(purposes)) return null;
  const decoded: ConsentPurpose[] = [];
  for (const item of purposes) {
    const purpose = record(item);
    if (!purpose) return null;
    const { key, version, askedBy, label, description } = purpose;
    if (
      typeof key !== 'string' ||
      !wholeNumber(version) ||
      !ASKED_BY.has(askedBy) ||
      typeof label !== 'string' ||
      typeof description !== 'string'
    ) {
      return null;
    }
    decoded.push({ key, version, askedBy: askedBy as ConsentAskedBy, label, description });
  }
  return { purposes: decoded };
}

export function decodeAccountConsent(value: unknown): AccountConsent | null {
  const purposes = record(value)?.['purposes'];
  if (!Array.isArray(purposes)) return null;
  const decoded: ConsentPurposeState[] = [];
  for (const item of purposes) {
    const state = record(item);
    if (!state) return null;
    const { purpose, version, decidedAt } = state;
    if (typeof purpose !== 'string' || !wholeNumber(version) || !STATES.has(state['state'])) return null;
    if (decidedAt !== null && typeof decidedAt !== 'string') return null;
    decoded.push({ purpose, version, state: state['state'] as ConsentState, decidedAt });
  }
  return { purposes: decoded };
}

export function decodeDataExport(value: unknown): DataExport | null {
  const body = record(value);
  if (!body) return null;
  const { id, status, requestedAt, expiresAt } = body;
  return typeof id === 'string' &&
    EXPORT_STATUSES.has(status) &&
    typeof requestedAt === 'string' &&
    typeof expiresAt === 'string'
    ? { id, status: status as DataExportStatus, requestedAt, expiresAt }
    : null;
}

export function decodeDataExports(value: unknown): DataExport[] | null {
  if (!Array.isArray(value)) return null;
  const decoded: DataExport[] = [];
  for (const item of value) {
    const exported = decodeDataExport(item);
    if (!exported) return null;
    decoded.push(exported);
  }
  return decoded;
}
