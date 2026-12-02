import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCardComponent,
  PcFieldComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../../models/account.models';
import { AccountApiService } from '../../../services/account-api.service';
import { SessionService } from '../../../services/session.service';
import { AccountFrameComponent } from '../../../shared/account-frame/account-frame.component';

/**
 * Changing the signed-in account's password (RP.0.5). It needs the current one, and ends every session the account
 * has — this one included — so the page goes to sign in, which says why.
 */
@Component({
  selector: 'pc-change-password',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    RouterLink,
    AccountFrameComponent,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCardComponent,
    PcFieldComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
  ],
  templateUrl: './change-password.component.html',
  styleUrl: './change-password.component.scss',
})
export class ChangePasswordComponent {
  private readonly accounts = inject(AccountApiService);
  private readonly session = inject(SessionService);
  private readonly router = inject(Router);

  protected readonly currentPassword = signal('');
  protected readonly newPassword = signal('');
  protected readonly submitting = signal(false);
  protected readonly problem = signal<Problem | null>(null);

  protected fieldError(field: string): string {
    return this.problem()?.fieldErrors[field]?.[0] ?? '';
  }

  protected async submit(): Promise<void> {
    if (this.submitting()) return;
    this.submitting.set(true);
    this.problem.set(null);

    const outcome = await this.accounts.changePassword(this.currentPassword(), this.newPassword());
    this.submitting.set(false);

    if (outcome.ok) {
      this.session.signedOutElsewhere();
      await this.router.navigate(['/account/sign-in'], { queryParams: { reason: 'password-changed' } });
      return;
    }

    this.currentPassword.set('');
    this.problem.set(outcome.problem);
  }
}
