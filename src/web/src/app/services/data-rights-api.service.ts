import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { NO_ANSWER, Outcome, Problem, decodeProblem } from '../models/account.models';
import { AccountDeleted, AccountExport, decodeDeleted, decodeExport } from '../models/data-rights.models';
import { call } from './gateway-call';

const EXPORTS = '/api/v1/me/exports';
const DELETIONS = '/api/v1/account/deletions';

/** An archive the browser has in hand: its bytes and the name the server gave it. */
export interface ExportArchive {
  readonly blob: Blob;
  readonly fileName: string;
}

/**
 * The signed-in account's data export and the deletion of the account itself (RP.0.8, AC-05).
 *
 * The archive is read as a `Blob` through the same session as every other call, rather than by sending the
 * browser to the URL: the response is `no-store`, and a navigation would leave the file in the browser's own
 * history of visited addresses.
 */
@Injectable({ providedIn: 'root' })
export class DataRightsApiService {
  private readonly http = inject(HttpClient);

  /** Asks for an export. The answer is the operation resource, not the archive. */
  requestExport(): Promise<Outcome<AccountExport>> {
    return call(this.http.post<unknown>(EXPORTS, {}), decodeExport);
  }

  getExport(exportId: string): Promise<Outcome<AccountExport>> {
    return call(this.http.get<unknown>(`${EXPORTS}/${encodeURIComponent(exportId)}`), decodeExport);
  }

  /** The archive itself. The file name is the server's, read from the response. */
  async downloadExport(exportId: string, fallbackFileName: string): Promise<Outcome<ExportArchive>> {
    try {
      const response = await firstValueFrom(
        this.http.get(`${EXPORTS}/${encodeURIComponent(exportId)}/archive`, {
          observe: 'response',
          responseType: 'blob',
        }),
      );

      return response.body
        ? {
            ok: true,
            value: {
              blob: response.body,
              fileName: fileNameOf(response.headers.get('content-disposition'), fallbackFileName),
            },
          }
        : { ok: false, problem: NO_ANSWER };
    } catch (error) {
      return { ok: false, problem: await problemOf(error) };
    }
  }

  /** Deletes the account. The current password is the proof the person owns it. */
  deleteAccount(currentPassword: string): Promise<Outcome<AccountDeleted>> {
    return call(this.http.post<unknown>(DELETIONS, { currentPassword }), decodeDeleted);
  }
}

/** The server's own file name, when it sent one; never a name this page invented from an id. */
function fileNameOf(contentDisposition: string | null, fallback: string): string {
  const starred = contentDisposition?.match(/filename\*=UTF-8''([^;]+)/i);
  if (starred) return decodeURIComponent(starred[1]);

  const plain = contentDisposition?.match(/filename="?([^";]+)"?/i);
  return plain ? plain[1] : fallback;
}

/**
 * A problem out of a `blob` response. The body arrives as a `Blob` because the request asked for one, so the
 * JSON problem inside it has to be read back before it can be decoded.
 */
async function problemOf(error: unknown): Promise<Problem> {
  const response = error as { status?: number; error?: unknown };
  if (typeof response?.status !== 'number' || response.status <= 0) return NO_ANSWER;

  if (response.error instanceof Blob) {
    try {
      return decodeProblem(response.status, JSON.parse(await response.error.text()));
    } catch {
      return decodeProblem(response.status, null);
    }
  }

  return decodeProblem(response.status, response.error ?? null);
}
