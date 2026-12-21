import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  PcButtonComponent,
  PcFieldComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcSkeletonComponent,
} from '@pantry-cooks/ui';

import { NO_ANSWER, Problem } from '../../models/account.models';
import { HOUSEHOLD_LIMITS, InvitationPreview } from '../../models/household.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { SessionService } from '../../services/session.service';
import { HeldInvitation } from './held-invitation';
import { fieldProblem, suggestedName, wholeProblem } from './household-words';

type JoinState = 'checking' | 'no-token' | 'signed-out' | 'ready' | 'refused';

/**
 * Where an invitation's link leads (AC-02, RP.5.1), a **flow** of one step: which household, who asked, what to be called
 * there, join. Nothing is shared until the button is pressed.
 *
 * No guard: the guard would put the page's address, token and all, in the sign-in page's query string. Somebody signed
 * out is offered sign-in here, and the token waits in memory (`HeldInvitation`) while they do it.
 */
@Component({
  selector: 'pc-join-household',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe,
    FormsModule,
    RouterLink,
    PcButtonComponent,
    PcFieldComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSkeletonComponent,
  ],
  templateUrl: './join-household.component.html',
  styleUrl: './join-household.component.scss',
})
export class JoinHouseholdComponent {
  private readonly api = inject(HouseholdsApiService);
  private readonly held = inject(HeldInvitation);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly sessions = inject(SessionService);

  protected readonly limits = HOUSEHOLD_LIMITS;

  /** Where sign-in comes back to: this page, with no token in it. */
  protected readonly returnTo = { returnUrl: '/households/join' };

  protected readonly state = signal<JoinState>('checking');
  protected readonly preview = signal<InvitationPreview | null>(null);
  protected readonly refusal = signal<Problem | null>(null);
  protected readonly yourName = signal('');
  protected readonly joining = signal(false);
  protected readonly problem = signal<Problem | null>(null);

  constructor() {
    this.takeToken();
    void this.check();
  }

  protected async check(): Promise<void> {
    const token = this.held.get();
    if (!token) {
      this.state.set('no-token');
      return;
    }

    this.state.set('checking');
    await this.sessions.ensureChecked();
    const session = this.sessions.session();
    if (session.status === 'degraded') {
      this.refuse(NO_ANSWER);
      return;
    }
    if (session.status !== 'signed-in') {
      this.state.set('signed-out');
      return;
    }

    const answer = await this.api.preview(token);
    if (!answer.ok) {
      this.refuse(answer.problem);
      return;
    }

    this.preview.set(answer.value);
    this.yourName.set(suggestedName(session.displayName));
    this.state.set('ready');
  }

  protected nameError(): string {
    return fieldProblem(this.problem(), 'yourName');
  }

  protected joinRefusal(): string {
    return wholeProblem(this.problem());
  }

  protected async join(): Promise<void> {
    const token = this.held.get();
    if (!token || this.joining()) return;

    this.joining.set(true);
    this.problem.set(null);
    const answer = await this.api.accept(token, this.yourName().trim());
    this.joining.set(false);

    if (!answer.ok) {
      // Used or cancelled while they were reading: there is no form to put right.
      if (answer.problem.status === 404) this.refuse(answer.problem);
      else this.problem.set(answer.problem);
      return;
    }

    this.held.letGo();
    await this.router.navigate(['/households', answer.value.slug], { replaceUrl: true });
  }

  protected notNow(): void {
    this.held.letGo();
  }

  private refuse(problem: Problem): void {
    if (problem.status === 404) this.held.letGo();
    this.refusal.set(problem);
    this.state.set('refused');
  }

  /** Reads the link's fragment, which no server was sent, and takes it out of the address bar and the history. */
  private takeToken(): void {
    const token = new URLSearchParams(this.route.snapshot.fragment ?? '').get('token')?.trim();
    if (!token) return;
    this.held.hold(token);
    void this.router.navigate([], { relativeTo: this.route, replaceUrl: true });
  }
}
