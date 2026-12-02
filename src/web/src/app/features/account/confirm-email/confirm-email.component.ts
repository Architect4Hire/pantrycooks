import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  PcButtonComponent,
  PcCardComponent,
  PcFieldComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcSkeletonComponent,
} from '@pantry-cooks/ui';

import { AccountCodes, Problem } from '../../../models/account.models';
import { AccountApiService } from '../../../services/account-api.service';
import { AccountFrameComponent } from '../../../shared/account-frame/account-frame.component';
import { takeAccountLink } from '../link-fragment';

type ConfirmState = 'confirming' | 'confirmed' | 'invalid' | 'no-link' | 'unavailable';

/**
 * Where a confirmation email's link lands (RP.0.5). It confirms the address as soon as it opens; a link that is
 * wrong, used or past its hour is one answer, with a form to send a new one.
 */
@Component({
  selector: 'pc-confirm-email',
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
    PcSkeletonComponent,
  ],
  templateUrl: './confirm-email.component.html',
  styleUrl: './confirm-email.component.scss',
})
export class ConfirmEmailComponent implements OnInit {
  private readonly accounts = inject(AccountApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly state = signal<ConfirmState>('confirming');
  protected readonly email = signal('');
  private token = '';

  protected readonly resending = signal(false);
  protected readonly resent = signal(false);
  protected readonly resendProblem = signal<Problem | null>(null);

  ngOnInit(): void {
    const link = takeAccountLink(this.route, this.router);
    if (!link) {
      this.state.set('no-link');
      return;
    }

    this.email.set(link.email);
    this.token = link.token;
    void this.confirm();
  }

  protected async confirm(): Promise<void> {
    this.state.set('confirming');
    const outcome = await this.accounts.confirmEmail(this.email(), this.token);
    this.state.set(
      outcome.ok
        ? 'confirmed'
        : outcome.problem.code === AccountCodes.confirmationInvalidToken
          ? 'invalid'
          : 'unavailable',
    );
  }

  protected async resend(): Promise<void> {
    if (this.resending()) return;
    this.resending.set(true);
    this.resent.set(false);
    this.resendProblem.set(null);
    const outcome = await this.accounts.resendConfirmation(this.email().trim());
    this.resending.set(false);
    if (outcome.ok) {
      this.resent.set(true);
    } else {
      this.resendProblem.set(outcome.problem);
    }
  }
}
