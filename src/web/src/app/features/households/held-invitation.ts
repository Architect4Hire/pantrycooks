import { Injectable } from '@angular/core';

/**
 * The invitation somebody arrived with, while they sign in (AC-02, RP.5.1). In memory only: it lets whoever has it into
 * a household, so it is in no storage, no query string and, once read, not in the address bar. A reload loses it, and
 * the link it came from still works.
 */
@Injectable({ providedIn: 'root' })
export class HeldInvitation {
  private token: string | null = null;

  hold(token: string): void {
    this.token = token;
  }

  get(): string | null {
    return this.token;
  }

  letGo(): void {
    this.token = null;
  }
}
