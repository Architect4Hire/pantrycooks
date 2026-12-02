import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCardComponent,
  PcChoiceGroupComponent,
  PcChoiceOption,
  PcDialogComponent,
  PcFactComponent,
  PcFactsComponent,
  PcFieldComponent,
  PcFormSectionComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcRuledListComponent,
  PcSkeletonComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';

import { ConsentService } from '../../../core/consent.service';
import { Problem } from '../../../models/account.models';
import { Consent } from '../../../models/consent.models';
import { AccountDataGroup, AccountExport, DataRightsCodes, ExportStatus } from '../../../models/data-rights.models';
import { DataRightsApiService } from '../../../services/data-rights-api.service';
import { SessionService } from '../../../services/session.service';
import { AccountFrameComponent } from '../../../shared/account-frame/account-frame.component';

/** What the page is doing: it has not read yet, it could not read, or it is showing the record. */
type PageState =
  | { readonly status: 'reading' }
  | { readonly status: 'unavailable'; readonly problem: Problem }
  | { readonly status: 'ready'; readonly consent: Consent };

/**
 * What each purpose is for, in words. Product copy rather than domain data, so it lives with the page that says
 * it; the keys are the server's, and a purpose with no words here still shows, by its key.
 */
const PURPOSE_WORDS: Readonly<Record<string, { label: string; hint: string }>> = {
  essential: {
    label: 'Keeping you signed in',
    hint: 'One cookie for your session, and the token that stops another site acting as you. Not a choice: without it nobody can sign in.',
  },
  analytics: {
    label: 'Understanding how PantryCooks is used',
    hint: 'Counts of what is searched for, saved and cooked, so we know what to build. Ours alone, never sold or shared.',
  },
  advertising: {
    label: 'Advertising measured against this browser',
    hint: 'Whether an advertiser may be told this browser saw an ad. Your diets, allergens and household are never sent to one, whichever you choose.',
  },
  'marketing-email': {
    label: 'Email about new recipes',
    hint: 'Seasonal recipes and what the test kitchen has been up to. Email about your account itself is not a choice — a password reset has to arrive.',
  },
};

/**
 * Privacy and your data (RP.0.8, AC-05, NF-09): the privacy choices, a download of everything PantryCooks holds
 * about the account, and deleting the account.
 *
 * A **detail page**: `pc-page-head`, then one topic card per thing a person can do about their data. It sits in
 * `AccountFrameComponent` with the other account pages, because the signed-in shell does not exist yet.
 *
 * **Nothing here is computed in the browser.** What an export carries and what deletion erases are the server's
 * own lists, read from its answers; the page shows the words it was given. The one thing the page decides is
 * whether the Delete button is enabled, which is a guard against a mis-click and not a rule.
 */
@Component({
  selector: 'pc-privacy',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    AccountFrameComponent,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCardComponent,
    PcChoiceGroupComponent,
    PcDialogComponent,
    PcFactComponent,
    PcFactsComponent,
    PcFieldComponent,
    PcFormSectionComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcRuledListComponent,
    PcSkeletonComponent,
    PcTopicCardComponent,
  ],
  templateUrl: './privacy.component.html',
  styleUrl: './privacy.component.css',
})
export class PrivacyComponent implements OnInit {
  private readonly consentService = inject(ConsentService);
  private readonly api = inject(DataRightsApiService);
  private readonly session = inject(SessionService);

  protected readonly state = signal<PageState>({ status: 'reading' });

  // The consent form.
  protected readonly granted = signal<readonly string[]>([]);
  protected readonly savingConsent = signal(false);
  protected readonly consentSaved = signal(false);
  protected readonly consentProblem = signal<Problem | null>(null);

  // The export.
  protected readonly exportState = signal<AccountExport | null>(null);
  protected readonly requesting = signal(false);
  protected readonly downloading = signal(false);
  protected readonly exportProblem = signal<Problem | null>(null);

  // The deletion.
  protected readonly deleteOpen = signal(false);
  protected readonly deletePassword = signal('');
  protected readonly deleteConfirmation = signal('');
  protected readonly deleting = signal(false);
  protected readonly deleteProblem = signal<Problem | null>(null);
  protected readonly deleted = signal<readonly AccountDataGroup[] | null>(null);

  /** The phrase that has to be typed before the button works. A guard against a mis-click, not a rule. */
  protected readonly confirmationPhrase = 'delete my account';

  protected readonly consent = computed(() => {
    const state = this.state();
    return state.status === 'ready' ? state.consent : null;
  });

  /** Every purpose a person decides, as a choice tile. `essential` is stated separately, not offered. */
  protected readonly purposeOptions = computed<readonly PcChoiceOption[]>(() =>
    (this.consent()?.options.optional ?? []).map((purpose) => ({
      value: purpose,
      label: PURPOSE_WORDS[purpose]?.label ?? purpose,
      hint: PURPOSE_WORDS[purpose]?.hint,
    })),
  );

  /** The one purpose that is not a choice, shown so the person knows what it is for. */
  protected readonly essential = computed(
    () => this.consent()?.decisions.find((decision) => decision.required) ?? null,
  );

  protected readonly essentialWords = computed(() => PURPOSE_WORDS['essential']);

  /** What an export carries, in the server's words. Read from the request, or from the account's own list. */
  protected readonly exportContents = computed<readonly AccountDataGroup[]>(() => this.exportState()?.contents ?? []);

  protected readonly exportReady = computed(() => this.exportState()?.status === ExportStatus.ready);

  protected readonly exportExpired = computed(() => this.exportState()?.status === ExportStatus.expired);

  protected readonly canDelete = computed(
    () =>
      this.deletePassword().length > 0 &&
      this.deleteConfirmation().trim().toLowerCase() === this.confirmationPhrase &&
      !this.deleting(),
  );

  ngOnInit(): void {
    void this.read();
  }

  protected async read(): Promise<void> {
    this.state.set({ status: 'reading' });
    this.consentProblem.set(null);
    this.consentSaved.set(false);

    await this.consentService.refresh();
    const record = this.consentService.record();
    if (!record) {
      this.state.set({
        status: 'unavailable',
        problem: {
          status: 0,
          code: 'response.malformed',
          title: 'We could not read your privacy choices.',
          fieldErrors: {},
          retry: 'same',
        },
      });
      return;
    }

    this.fill(record);
  }

  protected async saveConsent(): Promise<void> {
    if (this.savingConsent()) return;

    this.savingConsent.set(true);
    this.consentProblem.set(null);
    this.consentSaved.set(false);

    const chosen = this.granted();
    const answers = Object.fromEntries(
      (this.consent()?.options.optional ?? []).map((purpose) => [purpose, chosen.includes(purpose)]),
    );

    const saved = await this.consentService.save(answers, 'settings');
    this.savingConsent.set(false);

    const record = this.consentService.record();
    if (!saved || !record) {
      this.consentProblem.set({
        status: 0,
        code: 'response.malformed',
        title: 'Your choices could not be saved. Try again.',
        fieldErrors: {},
        retry: 'same',
      });
      return;
    }

    this.fill(record);
    this.consentSaved.set(true);
  }

  protected async requestExport(): Promise<void> {
    if (this.requesting()) return;

    this.requesting.set(true);
    this.exportProblem.set(null);

    const outcome = await this.api.requestExport();
    this.requesting.set(false);

    if (!outcome.ok) {
      this.exportProblem.set(outcome.problem);
      return;
    }

    this.exportState.set(outcome.value);
  }

  /**
   * Saves the archive from the bytes the page already has, rather than sending the browser to the URL: the
   * response is `no-store`, and a navigation would leave the address in the browser's own history.
   */
  protected async download(): Promise<void> {
    const current = this.exportState();
    if (!current || this.downloading()) return;

    this.downloading.set(true);
    this.exportProblem.set(null);

    const outcome = await this.api.downloadExport(current.exportId, current.fileName);
    this.downloading.set(false);

    if (!outcome.ok) {
      this.exportProblem.set(outcome.problem);

      // Expired, most likely: read the request again so the page says so rather than offering the button again.
      const again = await this.api.getExport(current.exportId);
      this.exportState.set(again.ok ? again.value : null);
      return;
    }

    save(outcome.value.blob, outcome.value.fileName);
    const again = await this.api.getExport(current.exportId);
    if (again.ok) this.exportState.set(again.value);
  }

  protected openDelete(): void {
    this.deletePassword.set('');
    this.deleteConfirmation.set('');
    this.deleteProblem.set(null);
    this.deleteOpen.set(true);
  }

  protected async deleteAccount(): Promise<void> {
    if (!this.canDelete()) return;

    this.deleting.set(true);
    this.deleteProblem.set(null);

    const outcome = await this.api.deleteAccount(this.deletePassword());
    this.deleting.set(false);
    this.deletePassword.set('');

    if (!outcome.ok) {
      this.deleteProblem.set(outcome.problem);
      return;
    }

    // The account is gone. The session's cookie is cleared and the browser's own copy of the privacy choices
    // goes with it: what is left belongs to nobody.
    this.deleteOpen.set(false);
    this.deleted.set(outcome.value.erased);
    this.consentService.forgetAccount();
    await this.session.signOut();
  }

  protected fieldError(field: string): string {
    return this.deleteProblem()?.fieldErrors[field]?.[0] ?? '';
  }

  protected exhausted(): boolean {
    return this.exportProblem()?.code === DataRightsCodes.exportExhausted;
  }

  protected gone(): boolean {
    return this.exportProblem()?.code === DataRightsCodes.exportGone;
  }

  private fill(consent: Consent): void {
    this.state.set({ status: 'ready', consent });
    this.granted.set(
      consent.decisions
        .filter((decision) => !decision.required && decision.granted)
        .map((decision) => decision.purpose),
    );
  }
}

/** Hands the archive to the browser to save. Browser-only, and this page is never server-rendered. */
function save(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.click();
  URL.revokeObjectURL(url);
}
