import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCardComponent,
  PcChoiceGroupComponent,
  PcChoiceOption,
  PcFieldComponent,
  PcFormSectionComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcSkeletonComponent,
  PcTokenChipComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../../models/account.models';
import { PreferenceChoice, PreferenceChoices, Preferences, PreferencesCodes } from '../../../models/preferences.models';
import { PreferencesApiService } from '../../../services/preferences-api.service';
import { AccountFrameComponent } from '../../../shared/account-frame/account-frame.component';

type LoadState = 'loading' | 'ready' | 'error';

/** What the form holds while the person edits it. Household size is text: an empty field means "not told". */
interface Draft {
  readonly diets: readonly string[];
  readonly allergens: readonly string[];
  readonly dislikes: readonly string[];
  readonly skillLevel: readonly string[];
  readonly unitSystem: readonly string[];
  readonly householdSize: string;
}

function draftOf(preferences: Preferences): Draft {
  return {
    diets: preferences.diets,
    allergens: preferences.allergens,
    dislikes: preferences.dislikes,
    skillLevel: preferences.skillLevel ? [preferences.skillLevel] : [],
    unitSystem: [preferences.unitSystem],
    householdSize: preferences.householdSize === null ? '' : String(preferences.householdSize),
  };
}

const sameList = (a: readonly string[], b: readonly string[]) =>
  a.length === b.length && a.every((value, index) => value === b[index]);

const sameSet = (a: readonly string[], b: readonly string[]) =>
  a.length === b.length && a.every((value) => b.includes(value));

/**
 * The account's preferences (RP.0.7, AC-03): a settings page — the page head, one fixed place for what is true of
 * the whole page, and one card holding the form under one Save. Diets, allergens and dislikes are sensitive (NF-09):
 * this page sends them in a body, keeps them in memory only, and never logs them.
 *
 * What the choices mean is the server's: the page lists the answers it is given, sends what was picked, and shows the
 * server's word on a refusal. A save made from an old read is refused; the page then loads the latest version and
 * keeps what the person had typed.
 */
@Component({
  selector: 'pc-preferences',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    RouterLink,
    AccountFrameComponent,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCardComponent,
    PcChoiceGroupComponent,
    PcFieldComponent,
    PcFormSectionComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSkeletonComponent,
    PcTokenChipComponent,
  ],
  templateUrl: './preferences.component.html',
  styleUrl: './preferences.component.scss',
})
export class PreferencesComponent {
  private readonly api = inject(PreferencesApiService);
  private readonly document = inject(DOCUMENT);
  private readonly dislikeInput = viewChild<ElementRef<HTMLInputElement>>('dislikeInput');

  protected readonly state = signal<LoadState>('loading');
  protected readonly loadProblem = signal<Problem | null>(null);
  protected readonly choices = signal<PreferenceChoices | null>(null);
  protected readonly saved = signal<Preferences | null>(null);

  protected readonly diets = signal<readonly string[]>([]);
  protected readonly allergens = signal<readonly string[]>([]);
  protected readonly dislikes = signal<readonly string[]>([]);
  protected readonly skillLevel = signal<readonly string[]>([]);
  protected readonly unitSystem = signal<readonly string[]>([]);
  protected readonly householdSize = signal('');
  protected readonly newDislike = signal('');
  protected readonly dislikeAdvice = signal('');
  /** Said before sending: a number that is not whole cannot be read as a household size at all. */
  protected readonly householdSizeAdvice = signal('');

  protected readonly saving = signal(false);
  protected readonly saveProblem = signal<Problem | null>(null);
  /** What is true of the whole page: someone else saved meanwhile, and what the page did about it. */
  protected readonly pageNotice = signal('');
  protected readonly savedJustNow = signal(false);

  protected readonly dietOptions = computed(() => this.options(this.choices()?.diets));
  protected readonly allergenOptions = computed(() => this.options(this.choices()?.allergens));
  protected readonly skillOptions = computed(() => this.options(this.choices()?.skillLevels));
  protected readonly unitOptions = computed(() => this.options(this.choices()?.unitSystems));

  protected readonly unsaved = computed(() => {
    const saved = this.saved();
    if (!saved) return false;
    const was = draftOf(saved);
    return !(
      sameSet(was.diets, this.diets()) &&
      sameSet(was.allergens, this.allergens()) &&
      sameList(was.dislikes, this.dislikes()) &&
      sameList(was.skillLevel, this.skillLevel()) &&
      sameList(was.unitSystem, this.unitSystem()) &&
      was.householdSize === this.householdSize().trim()
    );
  });

  protected readonly atDislikeLimit = computed(
    () => this.dislikes().length >= (this.choices()?.maxDislikes ?? Number.POSITIVE_INFINITY),
  );

  constructor() {
    // A reload or a closed tab cannot be asked about in the page; the browser asks instead
    // (DESIGN-SYSTEM.md, "Confirmations").
    const warn = (event: BeforeUnloadEvent) => {
      if (this.unsaved()) event.preventDefault();
    };
    const window = this.document.defaultView;
    window?.addEventListener('beforeunload', warn);
    inject(DestroyRef).onDestroy(() => window?.removeEventListener('beforeunload', warn));

    void this.load();
  }

  protected fieldError(field: string): string {
    return this.saveProblem()?.fieldErrors[field]?.[0] ?? '';
  }

  protected householdSizeError(): string {
    return this.householdSizeAdvice() || this.fieldError('householdSize');
  }

  protected async load(): Promise<void> {
    this.state.set('loading');
    this.loadProblem.set(null);
    const [choices, preferences] = await Promise.all([this.api.getChoices(), this.api.getPreferences()]);

    if (!choices.ok || !preferences.ok) {
      this.loadProblem.set(!choices.ok ? choices.problem : preferences.ok ? null : preferences.problem);
      this.state.set('error');
      return;
    }

    this.choices.set(choices.value);
    this.adopt(preferences.value);
    this.state.set('ready');
  }

  protected addDislike(): void {
    const dislike = this.newDislike().trim();
    const choices = this.choices();
    this.dislikeAdvice.set('');
    if (!dislike || !choices) return;

    if (dislike.length > choices.dislikeMaxLength) {
      this.dislikeAdvice.set(`Keep each one to ${choices.dislikeMaxLength} characters.`);
      return;
    }
    if (this.dislikes().some((existing) => existing.toLocaleLowerCase() === dislike.toLocaleLowerCase())) {
      this.dislikeAdvice.set('That one is already on your list.');
      return;
    }
    if (this.atDislikeLimit()) {
      this.dislikeAdvice.set('Your list is full. Remove one to add another.');
      return;
    }

    this.dislikes.update((list) => [...list, dislike]);
    this.newDislike.set('');
    this.savedJustNow.set(false);
  }

  protected removeDislike(dislike: string): void {
    this.dislikes.update((list) => list.filter((existing) => existing !== dislike));
    this.savedJustNow.set(false);
    // The chip that held focus is gone; the field that adds one is the nearest sensible place.
    this.dislikeInput()?.nativeElement.focus();
  }

  protected edited(): void {
    this.savedJustNow.set(false);
  }

  protected async save(): Promise<void> {
    const saved = this.saved();
    if (this.saving() || !saved) return;

    const size = this.householdSize().trim();
    this.householdSizeAdvice.set(
      size !== '' && !Number.isInteger(Number(size)) ? 'Enter a whole number of people, or leave it empty.' : '',
    );
    if (this.householdSizeAdvice()) return;

    this.saving.set(true);
    this.saveProblem.set(null);
    this.savedJustNow.set(false);

    const outcome = await this.api.savePreferences({
      version: saved.version,
      diets: this.diets(),
      allergens: this.allergens(),
      dislikes: this.dislikes(),
      skillLevel: this.skillLevel()[0] ?? null,
      unitSystem: this.unitSystem()[0] ?? '',
      // Sent as typed; the server says whether it is a whole number in range.
      householdSize: size === '' ? null : Number(size),
    });
    this.saving.set(false);

    if (outcome.ok) {
      this.adopt(outcome.value);
      this.pageNotice.set('');
      this.savedJustNow.set(true);
      return;
    }

    if (outcome.problem.code === PreferencesCodes.stale) {
      await this.takeLatestVersion();
      return;
    }

    this.saveProblem.set(outcome.problem);
  }

  /**
   * Someone saved from another tab or device since this page loaded. The latest version becomes the one a save is
   * made from, and the person's own edits stay on the form for them to look over and save again.
   */
  private async takeLatestVersion(): Promise<void> {
    const latest = await this.api.getPreferences();
    if (!latest.ok) {
      this.saveProblem.set(latest.problem);
      return;
    }
    this.saved.set(latest.value);
    this.pageNotice.set(
      'Your preferences were changed somewhere else while you were editing. Your changes are still here: look them over, then save again to keep them.',
    );
  }

  private adopt(preferences: Preferences): void {
    const draft = draftOf(preferences);
    this.saved.set(preferences);
    this.diets.set(draft.diets);
    this.allergens.set(draft.allergens);
    this.dislikes.set(draft.dislikes);
    this.skillLevel.set(draft.skillLevel);
    this.unitSystem.set(draft.unitSystem);
    this.householdSize.set(draft.householdSize);
  }

  private options(choices: readonly PreferenceChoice[] | undefined): PcChoiceOption[] {
    return (choices ?? []).map((choice) => ({ value: choice.key, label: choice.label }));
  }
}
