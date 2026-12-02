import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { PcBannerComponent, PcButtonComponent } from '@pantry-cooks/ui';

import { ConsentService } from '../../core/consent.service';

/**
 * The privacy banner (RP.0.8, NF-09): asked once, of every visitor, and again only when the policy changes.
 *
 * **Where it lives.** In the application root, so it follows the visitor across public pages and the signed-in
 * app alike. It draws nothing on the server — a server-rendered page cannot know what this visitor chose and
 * must not, or it could not be cached for everyone — and nothing at all until the browser has read the answer,
 * so it never flashes a question that has already been answered.
 *
 * **Equal prominence.** "Accept all" and "Reject all" are the same size, the same shape and next to each other.
 * A banner that makes refusing harder than accepting is not consent, and the third choice is a link to the page
 * where each purpose is decided on its own rather than a quiet way out.
 *
 * **It cannot be dismissed.** There is no close control: closing a question is not answering it, and an answer
 * is what the record needs. A visitor who ignores it has refused everything, which is what silence means.
 */
@Component({
  selector: 'pc-consent-banner',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PcBannerComponent, PcButtonComponent],
  templateUrl: './consent-banner.component.html',
  styleUrl: './consent-banner.component.css',
})
export class ConsentBannerComponent implements OnInit {
  private readonly consent = inject(ConsentService);

  protected readonly saving = signal(false);
  protected readonly refused = signal(false);

  /** Shown only once the browser has read an answer and found it wanting. */
  protected readonly asks = computed(() => this.consent.asks());

  ngOnInit(): void {
    void this.consent.ensureRead();
  }

  protected async acceptAll(): Promise<void> {
    await this.answer(() => this.consent.acceptAll(this.consent.purposes(), 'banner'));
  }

  protected async rejectAll(): Promise<void> {
    await this.answer(() => this.consent.rejectAll(this.consent.purposes(), 'banner'));
  }

  /**
   * An answer the server would not take leaves the banner standing and says so: the alternative is a banner that
   * disappears while nothing has been recorded, which looks like consent and is not.
   */
  private async answer(save: () => Promise<boolean>): Promise<void> {
    if (this.saving()) return;

    this.saving.set(true);
    this.refused.set(false);
    const saved = await save();
    this.saving.set(false);
    if (!saved) this.refused.set(true);
  }
}
