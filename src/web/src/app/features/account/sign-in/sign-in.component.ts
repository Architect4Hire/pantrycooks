import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  PcButtonComponent,
  PcCardComponent,
  PcFieldComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
} from '@pantry-cooks/ui';

import { safeReturnUrl } from '../../../core/session.guards';
import { AccountCodes, Problem } from '../../../models/account.models';
import { AccountApiService } from '../../../services/account-api.service';
import { SessionService } from '../../../services/session.service';
import { AccountFrameComponent } from '../../../shared/account-frame/account-frame.component';

/** Why the page was opened, from `?reason=`: said once, above the form. */
const REASONS: Readonly<Record<string, string>> = {
  degraded: 'We could not check whether you are signed in just now. You can still sign in.',
  'password-changed':
    'Your password is changed, and every device signed in to your account has been signed out. Sign in with the new one.',
  'password-reset': 'Your password is changed. Sign in with the new one.',
  'email-confirmed': 'Your email address is confirmed. Sign in to start.',
};

/**
 * Signing in (RP.0.5). One short form: the gateway checks the password with Identity and sets the session cookie;
 * the page only ever learns the name to greet. An unconfirmed address is said only after the right password, and
 * the page offers to send the link again right there.
 */
@Component({
  selector: 'pc-sign-in',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    RouterLink,
    AccountFrameComponent,
    PcButtonComponent,
    PcCardComponent,
    PcFieldComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
  ],
  templateUrl: './sign-in.component.html',
  styleUrl: './sign-in.component.scss',
})
export class SignInComponent {
  private readonly session = inject(SessionService);
  private readonly accounts = inject(AccountApiService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  protected readonly email = signal('');
  protected readonly password = signal('');
  protected readonly submitting = signal(false);
  protected readonly problem = signal<Problem | null>(null);
  protected readonly resending = signal(false);
  protected readonly resent = signal(false);

  protected readonly reason = REASONS[this.route.snapshot.queryParamMap.get('reason') ?? ''] ?? '';
  private readonly returnUrl = safeReturnUrl(this.route.snapshot.queryParamMap.get('returnUrl'));

  protected unconfirmed(): boolean {
    return this.problem()?.code === AccountCodes.signInEmailUnconfirmed;
  }

  protected async submit(): Promise<void> {
    if (this.submitting()) return;
    this.problem.set(null);
    this.resent.set(false);

    if (!this.email().trim() || !this.password()) {
      this.problem.set({
        status: 400,
        code: 'account.signin.invalid_request',
        title: 'Enter your email address and password.',
        fieldErrors: {},
        retry: 'none',
      });
      return;
    }

    this.submitting.set(true);
    const outcome = await this.session.signIn(this.email().trim(), this.password());
    this.submitting.set(false);

    if (outcome.ok) {
      await this.router.navigateByUrl(this.returnUrl);
      return;
    }

    this.password.set('');
    this.problem.set(outcome.problem);
  }

  protected async resend(): Promise<void> {
    if (this.resending()) return;
    this.resending.set(true);
    const outcome = await this.accounts.resendConfirmation(this.email().trim());
    this.resending.set(false);
    if (outcome.ok) {
      this.problem.set(null);
      this.resent.set(true);
    } else {
      this.problem.set(outcome.problem);
    }
  }
}
