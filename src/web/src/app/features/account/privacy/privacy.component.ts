import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCardComponent,
  PcCheckboxComponent,
  PcFieldComponent,
  PcFormSectionComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcSkeletonComponent,
  PcSwitchComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../../models/account.models';
import {
  AccountConsent,
  ConsentPolicy,
  ConsentPurposeKeys,
  DataExport,
  archiveUrl,
} from '../../../models/consent.models';
import { ConsentApiService } from '../../../services/consent-api.service';
import { SessionService } from '../../../services/session.service';
import { ConsentService } from '../../../core/consent/consent.service';
import { AccountFrameComponent } from '../../../shared/account-frame/account-frame.component';

type LoadState = 'loading' | 'ready' | 'error' | 'deleted';

const dateFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'long' });

/**
 * Privacy and your data (RP.0.8, AC-05, NF-09): a settings page. One card holds the form the banner also answers —
 * what the account agrees to, under the server's words — and two topic cards sit beside it: a copy of everything the
 * account holds, and deleting the account.
 *
 * The page holds no export: "Get a copy" asks for one, and the link downloads an archive the server builds from what
 * the account holds at that moment. Deleting asks for the password and an "I understand", then signs this browser
 * out; every other device's session ends at its next check.
 */
@Component({
  selector: 'pc-privacy',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    RouterLink,
    AccountFrameComponent,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCardComponent,
    PcCheckboxComponent,
    PcFieldComponent,
    PcFormSectionComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSkeletonComponent,
    PcSwitchComponent,
    PcTopicCardComponent,
  ],
  templateUrl: './privacy.component.html',
  styleUrl: './privacy.component.scss',
})
export class PrivacyComponent {
  private readonly api = inject(ConsentApiService);
  private readonly consent = inject(ConsentService);
  private readonly session = inject(SessionService);

  protected readonly state = signal<LoadState>('loading');
  protected readonly loadProblem = signal<Problem | null>(null);
  protected readonly policy = signal<ConsentPolicy | null>(null);
  protected readonly account = signal<AccountConsent | null>(null);

  /** The banner's purposes as switches, each starting at the account's answer (unanswered is off). */
  protected readonly choices = signal<Readonly<Record<string, boolean>>>({});
  protected readonly savingChoices = signal(false);
  protected readonly choicesProblem = signal<Problem | null>(null);
  protected readonly choicesSaved = signal(false);

  protected readonly latestExport = signal<DataExport | null>(null);
  protected readonly exporting = signal(false);
  protected readonly exportProblem = signal<Problem | null>(null);

  protected readonly password = signal('');
  protected readonly understood = signal(false);
  protected readonly deleting = signal(false);
  protected readonly deleteProblem = signal<Problem | null>(null);
  protected readonly deleteAdvice = signal('');

  protected readonly bannerPurposes = computed(() =>
    (this.policy()?.purposes ?? []).filter((purpose) => purpose.askedBy === 'banner'),
  );

  /** Whether the account keeps its diets and allergies: changed on the preferences page, where they are. */
  protected readonly keepsSensitive = computed(
    () =>
      this.account()?.purposes.find((state) => state.purpose === ConsentPurposeKeys.sensitivePreferences)?.state ===
      'granted',
  );

  protected readonly downloadable = computed(() => {
    const latest = this.latestExport();
    return latest?.status === 'ready' ? latest : null;
  });

  constructor() {
    void this.load();
  }

  protected archiveUrl(exportId: string): string {
    return archiveUrl(exportId);
  }

  protected date(iso: string): string {
    return dateFormat.format(new Date(iso));
  }

  protected async load(): Promise<void> {
    this.state.set('loading');
    this.loadProblem.set(null);
    const [policy, account, exports] = await Promise.all([
      this.api.getPolicy(),
      this.api.getConsent(),
      this.api.listExports(),
    ]);
    const failed = [policy, account, exports].find((outcome) => !outcome.ok);
    if (failed && !failed.ok) {
      this.loadProblem.set(failed.problem);
      this.state.set('error');
      return;
    }
    if (!policy.ok || !account.ok || !exports.ok) return;

    this.policy.set(policy.value);
    this.adopt(account.value);
    this.latestExport.set(exports.value[0] ?? null);
    this.state.set('ready');
  }

  protected toggle(key: string, on: boolean): void {
    this.choices.update((choices) => ({ ...choices, [key]: on }));
    this.choicesSaved.set(false);
  }

  protected async saveChoices(): Promise<void> {
    if (this.savingChoices()) return;
    this.savingChoices.set(true);
    this.choicesProblem.set(null);
    this.choicesSaved.set(false);

    const outcome = await this.consent.decide(this.choices(), 'settings');
    this.savingChoices.set(false);
    if (!outcome.ok) {
      this.choicesProblem.set(outcome.problem);
      return;
    }

    const account = await this.api.getConsent();
    if (account.ok) this.adopt(account.value);
    this.choicesSaved.set(true);
  }

  protected async requestExport(): Promise<void> {
    if (this.exporting()) return;
    this.exporting.set(true);
    this.exportProblem.set(null);
    const outcome = await this.api.requestExport();
    this.exporting.set(false);
    if (outcome.ok) {
      this.latestExport.set(outcome.value);
    } else {
      this.exportProblem.set(outcome.problem);
    }
  }

  protected async deleteAccount(): Promise<void> {
    if (this.deleting()) return;
    this.deleteProblem.set(null);
    this.deleteAdvice.set(
      !this.password()
        ? 'Enter your password to delete your account.'
        : !this.understood()
          ? 'Tick the box to say you understand this cannot be undone.'
          : '',
    );
    if (this.deleteAdvice()) return;

    this.deleting.set(true);
    const outcome = await this.api.deleteAccount(this.password());
    this.deleting.set(false);

    if (!outcome.ok) {
      this.deleteProblem.set(outcome.problem);
      return;
    }

    this.password.set('');
    // The account is gone; this browser's session goes with it. Other devices end at their next check.
    await this.session.signOut();
    this.state.set('deleted');
  }

  protected passwordError(): string {
    return this.deleteProblem()?.fieldErrors['currentPassword']?.[0] ?? (this.password() ? '' : this.deleteAdvice());
  }

  protected understoodError(): string {
    return this.password() && !this.understood() ? this.deleteAdvice() : '';
  }

  private adopt(account: AccountConsent): void {
    this.account.set(account);
    this.choices.set(
      Object.fromEntries(
        this.bannerPurposes().map((purpose) => [
          purpose.key,
          account.purposes.find((state) => state.purpose === purpose.key)?.state === 'granted',
        ]),
      ),
    );
  }
}
