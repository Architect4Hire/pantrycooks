import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcBadgeComponent,
  PcButtonComponent,
  PcCardComponent,
  PcCardGridComponent,
  PcDialogComponent,
  PcFieldComponent,
  PcListShellComponent,
  PcListShellState,
  PcNoticeComponent,
  PcPageHeadComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../models/account.models';
import { HOUSEHOLD_LIMITS, HouseholdSummary } from '../../models/household.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { SessionService } from '../../services/session.service';
import { ROLE_WORDS, fieldProblem, peopleWords, suggestedName, wholeProblem } from './household-words';

/**
 * The households this account is in (AC-02, RP.5.1), a **library**: the personal one every account has, then the shared
 * ones. Making one is a dialog, because it is two short fields and the new household's own page comes next.
 */
@Component({
  selector: 'pc-households',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    RouterLink,
    PcBackLinkComponent,
    PcBadgeComponent,
    PcButtonComponent,
    PcCardComponent,
    PcCardGridComponent,
    PcDialogComponent,
    PcFieldComponent,
    PcListShellComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
  ],
  templateUrl: './households.component.html',
  styleUrl: './households.component.scss',
})
export class HouseholdsComponent {
  private readonly api = inject(HouseholdsApiService);
  private readonly router = inject(Router);
  private readonly sessions = inject(SessionService);

  protected readonly limits = HOUSEHOLD_LIMITS;
  protected readonly roleWords = ROLE_WORDS;
  protected readonly peopleWords = peopleWords;

  protected readonly households = signal<readonly HouseholdSummary[]>([]);
  protected readonly mayAddMore = signal(false);
  protected readonly listState = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);

  /** Said once, by the page somebody has just left: "You have left The Felkins." */
  protected readonly notice = signal(this.leftWords());

  protected readonly creating = signal(false);
  protected readonly name = signal('');
  protected readonly yourName = signal('');
  protected readonly saving = signal(false);
  protected readonly refused = signal<Problem | null>(null);

  constructor() {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.listState.set('loading');
    this.problem.set(null);

    const answer = await this.api.list();
    if (!answer.ok) {
      this.problem.set(answer.problem);
      this.listState.set('error');
      return;
    }

    this.households.set(answer.value.households);
    this.mayAddMore.set(answer.value.mayAddMore);
    this.listState.set('ready');
  }

  protected startCreating(): void {
    const session = this.sessions.session();
    this.name.set('');
    this.yourName.set(session.status === 'signed-in' ? suggestedName(session.displayName) : '');
    this.refused.set(null);
    this.creating.set(true);
  }

  protected errorOf(field: string): string {
    return fieldProblem(this.refused(), field);
  }

  protected refusal(): string {
    return wholeProblem(this.refused());
  }

  protected async create(): Promise<void> {
    if (this.saving()) return;
    this.saving.set(true);
    this.refused.set(null);

    const answer = await this.api.create(this.name().trim(), this.yourName().trim());
    this.saving.set(false);
    if (!answer.ok) {
      this.refused.set(answer.problem);
      return;
    }

    this.creating.set(false);
    await this.router.navigate(['/households', answer.value.slug]);
  }

  private leftWords(): string {
    const left: unknown = this.router.currentNavigation()?.extras.state?.['left'];
    return typeof left === 'string' ? `You have left ${left}.` : '';
  }
}
