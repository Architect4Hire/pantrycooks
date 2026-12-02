import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  PcButtonComponent,
  PcCardComponent,
  PcFieldComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../../models/account.models';
import { AccountApiService } from '../../../services/account-api.service';
import { AccountFrameComponent } from '../../../shared/account-frame/account-frame.component';

/**
 * Asking for a reset link (RP.0.5). The answer never says whether the address has an account: a confirmed one is
 * sent a link, and the page says the same thing either way.
 */
@Component({
  selector: 'pc-forgot-password',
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
  templateUrl: './forgot-password.component.html',
  styleUrl: './forgot-password.component.scss',
})
export class ForgotPasswordComponent {
  private readonly accounts = inject(AccountApiService);

  protected readonly email = signal('');
  protected readonly submitting = signal(false);
  protected readonly problem = signal<Problem | null>(null);
  protected readonly sentTo = signal('');

  protected fieldError(field: string): string {
    return this.problem()?.fieldErrors[field]?.[0] ?? '';
  }

  protected async submit(): Promise<void> {
    if (this.submitting()) return;
    this.submitting.set(true);
    this.problem.set(null);
    this.sentTo.set('');

    const email = this.email().trim();
    const outcome = await this.accounts.requestPasswordReset(email);
    this.submitting.set(false);

    if (outcome.ok) {
      this.sentTo.set(email);
    } else {
      this.problem.set(outcome.problem);
    }
  }
}
