import { Injectable } from '@angular/core';

/**
 * What one catalogue page just did, for the page it moves to: "Created Yuzu.", "Merged Courgette into Zucchini." The
 * next page says it once, in its one place for what is true of the whole page, and it is gone.
 */
@Injectable({ providedIn: 'root' })
export class CatalogNotices {
  private pending = '';

  leave(notice: string): void {
    this.pending = notice;
  }

  take(): string {
    const notice = this.pending;
    this.pending = '';
    return notice;
  }
}
