/**
 * The account's data export and its deletion, as exchanged with Identity through the gateway (RP.0.8, AC-05).
 * Decoded at the boundary.
 */

/** One group of the account's data, named by the server: what an export carries, what deletion erases. */
export interface AccountDataGroup {
  readonly name: string;
  readonly holds: string;
  /** `tombstoned`, `erased`, `transport-cleared` or `not-account-data`. */
  readonly disposition: string;
  readonly file: string | null;
}

/** An export request as its operation resource: `ready` while it can be downloaded, `expired` after. */
export interface AccountExport {
  readonly exportId: string;
  readonly status: string;
  readonly requestedAt: string;
  readonly readyAt: string | null;
  readonly expiresAt: string;
  readonly downloads: number;
  readonly fileName: string;
  readonly contents: readonly AccountDataGroup[];
}

/** A finished deletion, with the list the server acted on. */
export interface AccountDeleted {
  readonly status: string;
  readonly erased: readonly AccountDataGroup[];
}

/** The codes the privacy page branches on. The server's own. */
export const DataRightsCodes = {
  exportNotFound: 'account.export.not_found',
  exportGone: 'account.export.gone',
  exportExhausted: 'account.export.exhausted',
  deletionInvalid: 'account.deletion.invalid',
} as const;

export const ExportStatus = { ready: 'ready', expired: 'expired' } as const;

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

function decodeGroup(value: unknown): AccountDataGroup | null {
  const body = record(value);
  if (!body) return null;

  const { name, holds, disposition, file } = body;
  if (typeof name !== 'string' || typeof holds !== 'string' || typeof disposition !== 'string') return null;
  if (file !== null && file !== undefined && typeof file !== 'string') return null;

  return { name, holds, disposition, file: typeof file === 'string' ? file : null };
}

function decodeGroups(value: unknown): readonly AccountDataGroup[] | null {
  if (!Array.isArray(value)) return null;

  const groups: AccountDataGroup[] = [];
  for (const item of value) {
    const group = decodeGroup(item);
    if (!group) return null;
    groups.push(group);
  }

  return groups;
}

export function decodeExport(value: unknown): AccountExport | null {
  const body = record(value);
  if (!body) return null;

  const { exportId, status, requestedAt, readyAt, expiresAt, downloads, fileName } = body;
  const contents = decodeGroups(body['contents']);

  if (typeof exportId !== 'string' || typeof status !== 'string' || typeof fileName !== 'string') return null;
  if (typeof requestedAt !== 'string' || typeof expiresAt !== 'string') return null;
  if (typeof downloads !== 'number' || !Number.isInteger(downloads) || !contents) return null;
  if (readyAt !== null && readyAt !== undefined && typeof readyAt !== 'string') return null;

  return {
    exportId,
    status,
    requestedAt,
    readyAt: typeof readyAt === 'string' ? readyAt : null,
    expiresAt,
    downloads,
    fileName,
    contents,
  };
}

export function decodeDeleted(value: unknown): AccountDeleted | null {
  const body = record(value);
  if (!body) return null;

  const erased = decodeGroups(body['erased']);
  return typeof body['status'] === 'string' && erased ? { status: body['status'], erased } : null;
}
