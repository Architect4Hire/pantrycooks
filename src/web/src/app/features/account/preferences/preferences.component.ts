import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCardComponent,
  PcChoiceGroupComponent,
  PcChoiceOption,
  PcFieldComponent,
  PcFieldRowComponent,
  PcFormSectionComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcSkeletonComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../../models/account.models';
import { PreferenceCodes, Preferences } from '../../../models/preferences.models';
import { PreferencesApiService } from '../../../services/preferences-api.service';
import { AccountFrameComponent } from '../../../shared/account-frame/account-frame.component';

/** What the page is doing: it has not read yet, it could not read, or it is showing the record. */
type PageState =
  | { readonly status: 'reading' }
  | { readonly status: 'unavailable'; readonly problem: Problem }
  | { readonly status: 'ready'; readonly preferences: Preferences };

/**
 * How much a recipe should explain. Product copy rather than domain data, so it lives with the page that says
 * it; the keys are the server's.
 */
const SKILL_WORDS: Readonly<Record<string, { label: string; hint: string }>> = {
  beginner: { label: 'Just starting out', hint: 'Spell out the technique and name every tool.' },
  confident: { label: 'Confident', hint: 'The usual amount of detail.' },
  experienced: { label: 'Experienced', hint: 'Keep it short. I know what folding is.' },
};

const UNIT_WORDS: Readonly<Record<string, string>> = {
  us: 'US — cups, ounces, °F',
  metric: 'Metric — grams, millilitres, °C',
};

/**
 * The account's preferences (RP.0.7, AC-03): diets, allergens, ingredients to avoid, skill level, units, how many
 * it cooks for and where it shops.
 *
 * A **detail page**: `pc-page-head`, then one card of named sections under one Save
 * (DESIGN-SYSTEM.md, "The shape of a form"). It sits in `AccountFrameComponent` with the other account pages,
 * because the signed-in shell does not exist yet.
 *
 * **The sensitive parts** — diets, allergens and dislikes (NF-09) — are held in these signals while the form is
 * open and nowhere else. The page writes none of them to storage, puts none in a URL, and says nothing about them
 * outside the form.
 *
 * **The vocabulary is the server's.** The option lists arrive with the record, so a term Catalog adds later
 * (RP.0.9) appears here without a change. The words for the units and the skill levels are this page's, because
 * they are copy; a diet's or an allergen's label is read off its own key.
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
    PcFieldRowComponent,
    PcFormSectionComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSkeletonComponent,
  ],
  templateUrl: './preferences.component.html',
  styleUrl: './preferences.component.scss',
})
export class PreferencesComponent implements OnInit {
  private readonly api = inject(PreferencesApiService);

  protected readonly state = signal<PageState>({ status: 'reading' });
  protected readonly saving = signal(false);
  protected readonly saved = signal(false);
  protected readonly problem = signal<Problem | null>(null);

  /**
   * The one rule this page checks itself. `householdSize` is an `int` on the wire, so a fraction cannot be sent
   * for the server to refuse by field: the body would not deserialize and the answer would be about the body
   * rather than about this control. Everything else is the server's to judge.
   */
  protected readonly sizeProblem = signal('');

  // The form's own values, filled from the record once it arrives.
  protected readonly diets = signal<readonly string[]>([]);
  protected readonly allergens = signal<readonly string[]>([]);
  protected readonly dislikes = signal('');
  protected readonly units = signal<readonly string[]>(['us']);
  protected readonly skill = signal<readonly string[]>(['beginner']);
  protected readonly householdSize = signal('');
  protected readonly storeName = signal('');

  protected readonly options = computed(() => {
    const state = this.state();
    return state.status === 'ready' ? state.preferences.options : null;
  });

  protected readonly dietOptions = computed<readonly PcChoiceOption[]>(() =>
    (this.options()?.diets ?? []).map((key) => ({ value: key, label: wordsFor(key) })),
  );

  protected readonly allergenOptions = computed<readonly PcChoiceOption[]>(() =>
    (this.options()?.allergens ?? []).map((key) => ({ value: key, label: wordsFor(key) })),
  );

  protected readonly unitOptions = computed<readonly PcChoiceOption[]>(() =>
    (this.options()?.units ?? []).map((key) => ({ value: key, label: UNIT_WORDS[key] ?? wordsFor(key) })),
  );

  protected readonly skillOptions = computed<readonly PcChoiceOption[]>(() =>
    (this.options()?.skillLevels ?? []).map((key) => ({
      value: key,
      label: SKILL_WORDS[key]?.label ?? wordsFor(key),
      hint: SKILL_WORDS[key]?.hint,
    })),
  );

  /** The conflict the server reports when the record was saved elsewhere since this page read it. */
  protected readonly stale = computed(() => this.problem()?.code === PreferenceCodes.conflict);

  ngOnInit(): void {
    void this.read();
  }

  protected async read(): Promise<void> {
    this.state.set({ status: 'reading' });
    this.problem.set(null);
    this.saved.set(false);

    const outcome = await this.api.getPreferences();
    if (!outcome.ok) {
      this.state.set({ status: 'unavailable', problem: outcome.problem });
      return;
    }

    this.fill(outcome.value);
  }

  /**
   * After a conflict: takes the record saved elsewhere as the one to write over, and leaves every field on this
   * page as the person left it. Only the version and the option lists change, so the next Save is accepted and
   * writes what is on screen — which the notice says in so many words before this is pressed.
   *
   * It exists because an unsaved edit survives a recoverable error (`.claude/rules/frontend.md`, "Data and
   * errors"); re-reading the record would have silently replaced what the person had just typed.
   */
  protected async keepMyChanges(): Promise<void> {
    const outcome = await this.api.getPreferences();
    if (!outcome.ok) {
      this.problem.set(outcome.problem);
      return;
    }

    this.state.set({ status: 'ready', preferences: outcome.value });
    this.problem.set(null);
  }

  /**
   * `ngModel` on a `type="number"` control emits a number, or null for text that is not one, so what the field
   * holds is normalised to the string the form keeps. Without this a fraction reached `householdSize` as a
   * number and the save threw instead of saying anything.
   */
  protected setHouseholdSize(value: unknown): void {
    this.householdSize.set(value === null || value === undefined ? '' : String(value));
  }

  protected fieldError(field: string): string {
    if (field === 'householdSize' && this.sizeProblem()) return this.sizeProblem();
    return this.problem()?.fieldErrors[field]?.[0] ?? '';
  }

  protected async submit(): Promise<void> {
    const state = this.state();
    if (this.saving() || state.status !== 'ready') return;

    const size = this.householdSize().trim();
    const people = size.length > 0 ? Number(size) : null;
    if (people !== null && !Number.isInteger(people)) {
      this.sizeProblem.set('Enter a whole number of people.');
      return;
    }

    this.sizeProblem.set('');
    this.saving.set(true);
    this.problem.set(null);
    this.saved.set(false);

    const outcome = await this.api.savePreferences({
      diets: this.diets(),
      allergens: this.allergens(),
      dislikes: this.dislikes()
        .split('\n')
        .map((line) => line.trim())
        .filter((line) => line.length > 0),
      units: this.units()[0] ?? 'us',
      skill: this.skill()[0] ?? 'beginner',
      householdSize: people,
      defaultStoreName: this.storeName().trim().length > 0 ? this.storeName().trim() : null,
      version: state.preferences.version,
    });

    this.saving.set(false);

    if (!outcome.ok) {
      this.problem.set(outcome.problem);
      return;
    }

    this.fill(outcome.value);
    this.saved.set(true);
  }

  /** Puts the server's record on the form. The server's figures, formatted; the page computes nothing. */
  private fill(preferences: Preferences): void {
    this.state.set({ status: 'ready', preferences });
    this.sizeProblem.set('');
    this.diets.set(preferences.diets);
    this.allergens.set(preferences.allergens);
    this.dislikes.set(preferences.dislikes.join('\n'));
    this.units.set([preferences.units]);
    this.skill.set([preferences.skill]);
    this.householdSize.set(preferences.householdSize === null ? '' : String(preferences.householdSize));
    this.storeName.set(preferences.defaultStoreName ?? '');
  }
}

/** A managed key as words: `tree-nuts` reads "Tree nuts". No list to keep in step with Catalog's. */
function wordsFor(key: string): string {
  const words = key.replace(/-/g, ' ');
  return words.charAt(0).toUpperCase() + words.slice(1);
}
