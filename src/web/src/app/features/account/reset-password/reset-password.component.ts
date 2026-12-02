import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  PcButtonComponent,
  PcCardComponent,
  PcFieldComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
} from '@pantry-cooks/ui';

import { AccountCodes, Problem } from '../../../models/account.models';
import { AccountApiService } from '../../../services/account-api.service';
import { SessionService } from '../../../services/session.service';
import { AccountFrameComponent } from '../../../shared/account-frame/account-frame.component';
import { AccountLink, takeAccountLink } from '../link-fragment';

/**
 * Where a reset email's link lands (RP.0.5): a new password, once. Success ends every session the account had, this
 * browser's included, so the page goes to sign in.
 */
@Component({
  selector: 'pc-reset-password',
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
  templateUrl: './reset-password.component.html',
  styleUrl: './reset-password.component.scss',
})
export class ResetPasswordComponent implements OnInit {
  private readonly accounts = inject(AccountApiService);
  private readonly session = inject(SessionService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly link = signal<AccountLink | null>(null);
  protected readonly checked = signal(false);
  protected readonly newPassword = signal('');
  protected readonly submitting = signal(false);
  protected readonly problem = signal<Problem | null>(null);

  ngOnInit(): void {
    this.link.set(takeAccountLink(this.route, this.router));
    this.checked.set(true);
  }

  protected linkUsedUp(): boolean {
    return this.problem()?.code === AccountCodes.resetInvalidToken;
  }

  protected fieldError(field: string): string {
    return this.problem()?.fieldErrors[field]?.[0] ?? '';
  }

  protected async submit(): Promise<void> {
    const link = this.link();
    if (!link || this.submitting()) return;
    this.submitting.set(true);
    this.problem.set(null);

    const outcome = await this.accounts.resetPassword(link.email, link.token, this.newPassword());
    this.submitting.set(false);

    if (outcome.ok) {
      this.session.signedOutElsewhere();
      await this.router.navigate(['/account/sign-in'], { queryParams: { reason: 'password-reset' } });
      return;
    }

    this.problem.set(outcome.problem);
  }
}
