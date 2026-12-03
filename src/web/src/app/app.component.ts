import { CSP_NONCE, ChangeDetectionStrategy, Component, afterNextRender, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';

import { ConsentBannerComponent } from './core/consent/consent-banner.component';
import { ConsentService } from './core/consent/consent.service';

/**
 * The application root. It draws nothing of its own but the consent banner (RP.0.8), which every page of both halves
 * carries, started only in the browser once the page has rendered: the server cannot know what this browser said. The
 * signed-in shell, its page frame, the one gutter and an area's tone arrive with the first signed-in page that needs
 * them.
 *
 * It carries this response's CSP nonce as `ngCspNonce`, which is where Angular in the browser reads the nonce for
 * every style it adds after the server's — a lazy route's, an opened dialog's. On the server the nonce comes from
 * the request (`provideServerCspNonce`); in the signed-in shell the web host has already written it.
 */
@Component({
  selector: 'pc-root',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet, ConsentBannerComponent],
  host: { '[attr.ngCspNonce]': 'nonce' },
  template: '<router-outlet /><pc-consent-banner />',
})
export class AppComponent {
  protected readonly nonce = inject(CSP_NONCE, { optional: true });

  constructor() {
    const consent = inject(ConsentService);
    afterNextRender(() => consent.start());
  }
}
