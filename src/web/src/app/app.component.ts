import { CSP_NONCE, ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';

import { ConsentBannerComponent } from './shared/consent-banner/consent-banner.component';

/**
 * The application root. It draws nothing of its own but the privacy banner: the signed-in shell, its page frame,
 * the one gutter and an area's tone arrive with the first signed-in page that needs them.
 *
 * The banner is here because it belongs to the site rather than to a page — it has to follow a visitor from a
 * recipe to a search to the signed-in app, and both halves of the application are built from this root. It draws
 * nothing on the server and nothing until the browser has read the answer (RP.0.8).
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
}
