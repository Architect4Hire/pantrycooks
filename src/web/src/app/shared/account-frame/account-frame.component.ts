import { ChangeDetectionStrategy, Component } from '@angular/core';

/**
 * The frame of a page met before signing in, or about the account itself: sign in, sign up, confirm an address,
 * reset or change a password (RP.0.5) — and, until there is a signed-in shell, the catalogue editors' pages (RP.0.9).
 * These sit outside the signed-in shell (DESIGN-SYSTEM.md, "The frame"), so
 * this gives them what the shell would: the `main` landmark, the one gutter and the reading width. The page inside
 * draws its own `pc-page-head` and form.
 */
@Component({
  selector: 'pc-account-frame',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './account-frame.component.html',
  styleUrl: './account-frame.component.scss',
})
export class AccountFrameComponent {}
