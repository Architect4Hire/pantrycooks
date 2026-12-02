import { ChangeDetectionStrategy, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  PcButtonComponent,
  PcCardComponent,
  PcFieldComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../../models/account.models';
import { AccountApiService } from '../../../services/account-api.service';
import { AccountFrameComponent } from '../../../shared/account-frame/account-frame.component';

/**
 * Signing up (RP.0.5): a name, an address and a password. Identity answers the same whether or not the address has
 * an account, so the page always goes on to "Check your email" and offers to send the link again; a refused field
 * is said at that field, in the server's words.
 */
@Component({
  selector: 'pc-sign-up',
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
    PcTopicCardComponent,
  ],
  templateUrl: './sign-up.component.html',
  styleUrl: './sign-up.component.scss',
})
export class SignUpComponent {
  private readonly accounts = inject(AccountApiService);
  private readonly sentHeading = viewChild<ElementRef<HTMLElement>>('sentHeading');

  protected readonly displayName = signal('');
  protected readonly email = signal('');
  protected readonly password = signal('');
  protected readonly submitting = signal(false);
  protected readonly problem = signal<Problem | null>(null);
  protected readonly sent = signal(false);
  protected readonly resending = signal(false);
  protected readonly resent = signal(false);

  /** The server's message for a field, until the person changes it. */
  protected fieldError(field: string): string {
    return this.problem()?.fieldErrors[field]?.[0] ?? '';
  }

  protected edit(field: 'displayName' | 'email' | 'password', value: string): void {
    this[field].set(value);
    const problem = this.problem();
    if (problem?.fieldErrors[field]) {
      const { [field]: _cleared, ...rest } = problem.fieldErrors;
      this.problem.set({ ...problem, fieldErrors: rest });
    }
  }

  protected async submit(): Promise<void> {
    if (this.submitting()) return;
    this.submitting.set(true);
    this.problem.set(null);

    const outcome = await this.accounts.register(this.email().trim(), this.password(), this.displayName().trim());
    this.submitting.set(false);

    if (outcome.ok) {
      this.password.set('');
      this.sent.set(true);
      // The form is gone; the card that replaced it takes focus, so its heading is what is read next.
      queueMicrotask(() => this.sentHeading()?.nativeElement.focus());
      return;
    }

    this.problem.set(outcome.problem);
  }

  protected async resend(): Promise<void> {
    if (this.resending()) return;
    this.resending.set(true);
    this.resent.set(false);
    const outcome = await this.accounts.resendConfirmation(this.email().trim());
    this.resending.set(false);
    if (outcome.ok) {
      this.resent.set(true);
    } else {
      this.problem.set(outcome.problem);
    }
  }
}
