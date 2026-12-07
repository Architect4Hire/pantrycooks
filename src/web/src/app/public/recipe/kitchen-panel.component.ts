import { ChangeDetectionStrategy, Component, afterNextRender, computed, inject, input } from '@angular/core';
import { PcButtonComponent, PcTopicCardComponent } from '@pantry-cooks/ui';

import { SessionService } from '../../services/session.service';

/** Where a visitor signs in: the signed-in app's page, a full navigation to the other half. */
export const SIGN_IN_HREF = '/app/account/sign-in';

/**
 * One of the recipe page's personal panels — the pantry, this week's plan, the shopping list — before the feature it
 * belongs to exists (RP.1.10). Each becomes the real panel in its own prompt (RP.6.5, RP.5.8, RP.5.2).
 *
 * **Nothing personal on the server.** The server renders the signed-out prompt for everyone, because it never has
 * the visitor's session (`.claude/rules/seo-ssr.md`), so the server HTML is the same for every visitor. Once the page
 * is in the browser it asks the gateway who is signed in: someone who is not keeps the prompt; someone who is gets
 * the panel's `signedIn` sentence instead — a signed-in cook is never asked to sign in. A check that could not be
 * answered keeps the prompt, which is true of everyone.
 */
@Component({
  selector: 'pc-kitchen-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PcTopicCardComponent, PcButtonComponent],
  templateUrl: './kitchen-panel.component.html',
})
export class KitchenPanelComponent {
  readonly heading = input.required<string>();
  /** The sentence for a visitor who is not signed in: what signing in will show here. */
  readonly signedOut = input.required<string>();
  /** The sentence for a signed-in cook, until the feature exists. */
  readonly signedIn = input.required<string>();
  /** What signing in here is for, said after "Sign in" to a screen reader, so the page's three links differ. */
  readonly purpose = input.required<string>();

  private readonly session = inject(SessionService);
  protected readonly signedInNow = computed(() => this.session.session().status === 'signed-in');
  protected readonly signInHref = SIGN_IN_HREF;

  constructor() {
    afterNextRender(() => void this.session.ensureChecked());
  }
}
