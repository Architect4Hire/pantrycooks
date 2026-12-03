import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { PcButtonComponent, PcConsentBarComponent, PcSwitchComponent } from '@pantry-cooks/ui';

import { ConsentService } from './consent.service';

/**
 * The consent banner (RP.0.8, NF-09), on every page of both halves until this browser has answered the current words.
 * "Accept all" and "Reject all" are side by side and the same size, so saying no is as easy as saying yes; "Choose"
 * shows a switch for each purpose, every one starting off. The words are the server's (`ConsentService.policy`).
 *
 * It is drawn only in the browser, after the page: the server cannot know what this browser said, and a page it
 * renders is the same for every visitor. Held to the window by `pc-consent-bar`, it moves nothing on the page.
 */
@Component({
  selector: 'pc-consent-banner',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PcButtonComponent, PcConsentBarComponent, PcSwitchComponent],
  templateUrl: './consent-banner.component.html',
  styleUrl: './consent-banner.component.scss',
})
export class ConsentBannerComponent {
  protected readonly consent = inject(ConsentService);

  protected readonly choosing = signal(false);
  protected readonly chosen = signal<Readonly<Record<string, boolean>>>({});
  protected readonly saving = signal(false);

  protected choose(): void {
    this.chosen.set(Object.fromEntries(this.consent.bannerPurposes().map((purpose) => [purpose.key, false])));
    this.choosing.set(true);
  }

  protected toggle(key: string, on: boolean): void {
    this.chosen.update((chosen) => ({ ...chosen, [key]: on }));
  }

  protected acceptAll(): Promise<void> {
    return this.answer(this.all(true));
  }

  protected rejectAll(): Promise<void> {
    return this.answer(this.all(false));
  }

  protected saveChoices(): Promise<void> {
    return this.answer(this.chosen());
  }

  private all(granted: boolean): Record<string, boolean> {
    return Object.fromEntries(this.consent.bannerPurposes().map((purpose) => [purpose.key, granted]));
  }

  private async answer(choices: Readonly<Record<string, boolean>>): Promise<void> {
    if (this.saving()) return;
    this.saving.set(true);
    // The answer holds in this browser at once, and the banner goes. A signed-in account that could not record it is
    // given it again at its next sign-in, while its own answer is still unset.
    await this.consent.decide(choices, 'banner');
    this.saving.set(false);
  }
}
