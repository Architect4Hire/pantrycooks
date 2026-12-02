import { CSP_NONCE, ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';

/**
 * The application root. It draws nothing of its own: the signed-in shell, its page frame, the one gutter and an
 * area's tone arrive with the first signed-in page that needs them.
 *
 * It carries this response's CSP nonce as `ngCspNonce`, which is where Angular in the browser reads the nonce for
 * every style it adds after the server's — a lazy route's, an opened dialog's. On the server the nonce comes from
 * the request (`provideServerCspNonce`); in the signed-in shell the web host has already written it.
 */
@Component({
  selector: 'pc-root',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet],
  host: { '[attr.ngCspNonce]': 'nonce' },
  template: '<router-outlet />',
})
export class AppComponent {
  protected readonly nonce = inject(CSP_NONCE, { optional: true });
}
