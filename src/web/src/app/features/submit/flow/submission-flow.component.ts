import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterNextRender,
  computed,
  DestroyRef,
  inject,
  Injector,
  signal,
  viewChild,
} from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCheckboxComponent,
  PcChoiceOption,
  PcChoiceGroupComponent,
  PcFactComponent,
  PcFactsComponent,
  PcFieldComponent,
  PcFieldRowComponent,
  PcFormSectionComponent,
  PcGeneratedComponent,
  PcGeneratedKind,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcProgressComponent,
  PcRuledListComponent,
  PcSkeletonComponent,
  PcStatusPillComponent,
  PcStep,
  PcStepperComponent,
  PcTopicCardComponent,
  PcUploadItem,
  PcUploaderComponent,
  PcValidationIssue,
  PcValidationSummaryComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../../models/account.models';
import { MediaAsset } from '../../../models/media.models';
import {
  AssistKind,
  AssistProposal,
  AuthorDecision,
  LinePreview,
  ParsedRational,
  Submission,
  SubmissionAssist,
  SubmissionLine,
} from '../../../models/submission.models';
import { CatalogApiService } from '../../../services/catalog-api.service';
import { MediaApiService } from '../../../services/media-api.service';
import {
  BatchInput,
  RationalInput,
  StepInput,
  SubmissionWrite,
  SubmissionsApiService,
} from '../../../services/submissions-api.service';
import {
  ASSIST_ACCEPTS,
  ASSIST_HEADINGS,
  ASSIST_LEDES,
  DECISION_WORDS,
  PARSE_WORDS,
  STATUS_SENTENCES,
  STATUS_WORDS,
  assistReason,
  parseTone,
  statusTone,
  submissionRefusal,
} from '../submission-words';

/** One line as the form holds it while it is being typed. */
interface LineDraft {
  /** The line the server holds, or null for one not written yet. */
  readonly id: string | null;
  readonly text: string;
}

/** One step as the form holds it. */
interface StepDraft {
  readonly id: string | null;
  readonly text: string;
  /** How long it takes unattended, in minutes, or null. Seconds are the server's unit; the form asks in minutes. */
  readonly minutes: number | null;
  readonly lineIds: readonly string[];
}

/** The facets the tags step offers, in the order it asks about them. */
const FACETS = [
  { key: 'cuisines', facet: 'cuisine', label: 'Cuisine' },
  { key: 'courses', facet: 'course', label: 'Course' },
  { key: 'mealTypes', facet: 'meal-type', label: 'Meal' },
  { key: 'occasions', facet: 'occasion', label: 'Occasion' },
  { key: 'seasons', facet: 'season', label: 'Season' },
  { key: 'mainIngredients', facet: 'main-ingredient', label: 'Main ingredient' },
  { key: 'techniques', facet: 'technique', label: 'Technique' },
  { key: 'equipment', facet: 'equipment', label: 'Equipment' },
] as const;

/** At most ten terms to a facet, which is the server's own bound. */
const MAX_TERMS = 10;

const DIFFICULTIES: readonly PcChoiceOption[] = [
  { value: 'easy', label: 'Easy', hint: 'Anyone can make it.' },
  { value: 'medium', label: 'Medium', hint: 'A little practice helps.' },
  { value: 'hard', label: 'Hard', hint: 'Takes care and timing.' },
];

/** One step of the flow: its name, the help behind its disclosure, and the one sentence the card prints above it. */
interface FlowStep {
  readonly id: string;
  readonly label: string;
  readonly help: string;
  /**
   * What is optional on this step, in one sentence, printed by the card above the step's sections. The step itself
   * marks no field optional: the shell says it once, so no step can forget it and none says it twice
   * (`DESIGN-SYSTEM.md`, "The third shape: a flow").
   */
  readonly legend: string;
  /** Which of the form's fields this step owns, so a refusal about another step does not hold this one up. */
  readonly fields: readonly string[];
}

const STEPS: readonly FlowStep[] = [
  {
    id: 'details',
    label: 'The recipe',
    help: 'What it is called, how long it takes and how much it makes. Only the name is needed to keep a draft.',
    legend: 'Everything but the name can be left until later.',
    fields: ['title', 'summary', 'times', 'yield', 'difficulty'],
  },
  {
    id: 'ingredients',
    label: 'Ingredients',
    help: 'One ingredient to a line, the way you would write it down. We read each line as you type and keep your words exactly as written.',
    legend: 'Add as many or as few as you like for now; a recipe needs at least one before it is sent.',
    fields: ['ingredientGroups'],
  },
  {
    id: 'method',
    label: 'Method',
    help: 'One step to a line. We number them for you.',
    legend: 'A timer and the ingredients a step uses are both optional.',
    fields: ['stepGroups'],
  },
  {
    id: 'photos',
    label: 'Photos',
    help: 'A picture of the finished dish, and any others you want to show.',
    legend: 'Photos are optional, and you can add them after you have written the rest.',
    fields: ['heroPictureAssetId', 'galleryAssetIds'],
  },
  {
    id: 'tags',
    label: 'Tags',
    help: 'How people will find it. Choose from the words PantryCooks browses by.',
    legend: 'All of these are optional.',
    fields: ['taxonomy'],
  },
  {
    id: 'review',
    label: 'Review and send',
    help: 'Read it over, then send it to be checked.',
    legend: 'Nothing is published until a moderator has read it.',
    fields: [],
  },
];

/**
 * The needs the page works out for itself, as against the server's own refusals. Only these hold Continue back: a
 * server refusal is cleared by saving again, and Continue is what saves.
 */
const OWN_NEEDS: Readonly<Record<string, true>> = { title: true, ingredientGroups: true, stepGroups: true };

/** The control each refused field is revealed and focused at. A field with no control here is said and not moved to. */
const FIELD_CONTROLS: Readonly<Record<string, string>> = {
  title: 'submit-title',
  summary: 'submit-summary',
  'times.prepMinutes': 'submit-prep',
  'times.cookMinutes': 'submit-cook',
  'times.restMinutes': 'submit-rest',
  'yield.servings': 'submit-servings',
  'yield.text': 'submit-yield',
  ingredientGroups: 'submit-line-0',
  stepGroups: 'submit-step-0',
};

/** How often the photos step asks Media whether a picture has finished, and how many times. */
const PICTURE_POLL_MS = 1500;
const PICTURE_POLLS = 40;

/**
 * How often the review step asks whether a model has answered, and how many times. A model call takes tens of
 * seconds, so this waits longer than the photos step does and gives up after a few minutes rather than for ever.
 */
const ASSIST_POLL_MS = 2500;
const ASSIST_POLLS = 60;

/**
 * Writing one recipe (CM-01, RP.3.5), a flow: the head, the progress and stepper beside the step, and the step as
 * one wide topic card with its own sections and a footer of Back, Continue and Save and exit
 * (`DESIGN-SYSTEM.md`, "The third shape: a flow").
 *
 * **Nothing here publishes anything.** Sending puts the recipe in the moderation queue and nothing more; it becomes
 * public on a moderator's decision and never on this page's say-so. A draft saves as the cook goes, so the flow can
 * be left and picked up — which is what the route's `:id` is.
 *
 * The browser works nothing out. The total time, a step's number, whether the recipe may still be changed and what
 * each ingredient line was read as are all the server's, drawn here as they arrive
 * (`.claude/rules/frontend.md`, "Data and errors").
 */
@Component({
  selector: 'pc-submission-flow',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCheckboxComponent,
    PcChoiceGroupComponent,
    PcFactComponent,
    PcFactsComponent,
    PcFieldComponent,
    PcFieldRowComponent,
    PcFormSectionComponent,
    PcGeneratedComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcProgressComponent,
    PcRuledListComponent,
    PcSkeletonComponent,
    PcStatusPillComponent,
    PcStepperComponent,
    PcTopicCardComponent,
    PcUploaderComponent,
    PcValidationSummaryComponent,
  ],
  templateUrl: './submission-flow.component.html',
  styleUrl: './submission-flow.component.scss',
})
export class SubmissionFlowComponent {
  private readonly api = inject(SubmissionsApiService);
  private readonly media = inject(MediaApiService);
  private readonly catalog = inject(CatalogApiService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly injector = inject(Injector);

  /**
   * Whether this page is still on screen. A save and a picture's wait both finish after an answer arrives, and the
   * cook may have navigated away meanwhile; asking a destroyed view to render again throws.
   */
  private destroyed = false;

  protected readonly statusWords = STATUS_WORDS;
  protected readonly statusSentences = STATUS_SENTENCES;
  protected readonly decisionWords = DECISION_WORDS;
  protected readonly parseWords = PARSE_WORDS;
  protected readonly statusTone = statusTone;
  protected readonly parseTone = parseTone;
  protected readonly difficulties = DIFFICULTIES;
  protected readonly facets = FACETS;
  protected readonly maxTerms = MAX_TERMS;
  protected readonly assistHeadings = ASSIST_HEADINGS;
  protected readonly assistLedes = ASSIST_LEDES;
  protected readonly assistAccepts = ASSIST_ACCEPTS;
  protected readonly assistReason = assistReason;

  /** The recipe the server holds, or null while it is being read or before it exists. */
  protected readonly submission = signal<Submission | null>(null);
  protected readonly loading = signal(true);
  protected readonly problem = signal<Problem | null>(null);
  protected readonly saving = signal(false);
  protected readonly sending = signal(false);

  /** Where the cook is. */
  protected readonly stepIndex = signal(0);

  /** Said once, in the page's one live region: what the last save or send did. */
  protected readonly said = signal('');

  // ---- What is being typed ------------------------------------------------------------------------------
  protected readonly title = signal('');
  protected readonly summary = signal('');
  protected readonly prepMinutes = signal<string>('');
  protected readonly cookMinutes = signal<string>('');
  protected readonly restMinutes = signal<string>('');
  protected readonly servings = signal<string>('');
  protected readonly yieldText = signal('');
  protected readonly difficulty = signal<string[]>([]);
  protected readonly lines = signal<readonly LineDraft[]>([{ id: null, text: '' }]);
  protected readonly steps = signal<readonly StepDraft[]>([{ id: null, text: '', minutes: null, lineIds: [] }]);
  protected readonly heroAssetId = signal<string | null>(null);
  protected readonly galleryAssetIds = signal<readonly string[]>([]);
  protected readonly terms = signal<Readonly<Record<string, string[]>>>({});

  /** What the parser made of each line, by its place in the list; the step draws it beside the line. */
  protected readonly previews = signal<readonly LinePreview[]>([]);

  /** The terms Catalog offers, by facet key. */
  protected readonly offered = signal<Readonly<Record<string, readonly PcChoiceOption[]>>>({});

  /** Where the tags step's own read has got to: a data surface has every state (`.claude/rules/frontend.md`). */
  protected readonly tagsState = signal<'loading' | 'ready' | 'empty' | 'error'>('loading');
  protected readonly tagsProblem = signal<Problem | null>(null);
  protected readonly tagsMessage = computed(() =>
    submissionRefusal(this.tagsProblem(), 'The tags to choose from could not be loaded.'),
  );

  /** The pictures being uploaded now, as the uploader draws them. */
  protected readonly uploads = signal<PcUploadItem[]>([]);

  /** What moderation decided about this recipe, newest first; read from Community (PC-305). */
  protected readonly decisions = signal<readonly AuthorDecision[]>([]);

  // ---- AI help with the draft (AI-04, RP.3.6) ------------------------------------------------------------

  /**
   * What a model has proposed about this recipe, or null before it has been read. Always three proposals when it
   * is there, so the panel draws the same three parts and reasons about no absences.
   */
  protected readonly assist = signal<SubmissionAssist | null>(null);

  /** Which kind is being asked for, accepted or put aside, so only that part's buttons go busy. */
  protected readonly assistBusy = signal<AssistKind | 'all' | null>(null);

  /** What a refusal of an ask or an accept said, in the server's own words. */
  protected readonly assistProblem = signal<Problem | null>(null);

  protected readonly step = computed(() => STEPS[this.stepIndex()]);
  protected readonly onLastStep = computed(() => this.stepIndex() === STEPS.length - 1);

  /** The recipe is the author's to change, or it is not: the server's answer, never this page's reasoning. */
  protected readonly editable = computed(() => this.submission()?.editable ?? true);

  /**
   * The steps as the stepper shows them. A **read-out**: no step is `selectable`, because this flow moves by its own
   * Back and Continue, which know what has to be saved first — only a guided workflow run offers the list as a way
   * to move (`DESIGN-SYSTEM.md`, "The third shape: a flow").
   */
  protected readonly stepperSteps = computed<readonly PcStep[]>(() =>
    STEPS.map((step, index) => ({
      id: step.id,
      label: step.label,
      status: index === this.stepIndex() ? 'current' : index < this.stepIndex() ? 'done' : 'upcoming',
    })),
  );

  protected readonly progress = computed(() => Math.round(((this.stepIndex() + 1) / STEPS.length) * 100));

  /** "Step 2 of 6", in the server-independent arithmetic the progress bar is allowed. */
  protected readonly progressText = computed(() => `Step ${this.stepIndex() + 1} of ${STEPS.length}`);

  protected readonly errorMessage = computed(() => submissionRefusal(this.problem(), 'This recipe could not be read.'));

  /** What the server refused about one field, or '' — its words, never this page's guess at them. */
  protected readonly fieldErrors = computed(() => this.problem()?.fieldErrors ?? {});

  /**
   * What this step still needs, said above the buttons it is about. **This step's own**, and nothing another's: a
   * refusal about a cook time must not hold up the ingredients step, where there is no cook time to fix.
   */
  protected readonly needs = computed<readonly PcValidationIssue[]>(() => {
    const issues: PcValidationIssue[] = [];
    const mine = (path: string) => this.step().fields.some((field) => path === field || path.startsWith(`${field}.`));

    // A recipe is identified by its name before it has anything else, so the first step cannot be left without one.
    if (this.stepIndex() === 0 && this.title().trim() === '') {
      issues.push({ path: 'title', message: 'Give your recipe a name, so it can be kept.', severity: 'error' });
    }

    // What sending needs, said on the step that sends and not before: a cook writing the details has not failed to
    // add ingredients yet.
    if (this.onLastStep()) {
      if (this.filledLines().length === 0) {
        issues.push({
          path: 'ingredientGroups',
          message: 'Add what the recipe is made from before sending it.',
          severity: 'error',
        });
      }

      if (this.filledSteps().length === 0) {
        issues.push({ path: 'stepGroups', message: 'Add how to make it before sending it.', severity: 'error' });
      }
    }

    // The server's own words, on the step that owns the field. One about another step is kept — it is still true —
    // and said there, where it can be acted on.
    for (const [path, messages] of Object.entries(this.fieldErrors())) {
      for (const message of messages) {
        if (mine(path) || this.onLastStep()) issues.push({ path, message, severity: 'error' });
      }
    }

    for (const warning of this.submission()?.warnings ?? []) {
      if (mine(warning.path) || this.onLastStep()) {
        issues.push({ path: warning.path, message: warning.message, severity: 'warning' });
      }
    }

    return issues;
  });

  /**
   * What this step needs **that the page itself knows about**: the name, and on the last step the ingredients and
   * the method. What Continue is held to.
   *
   * Deliberately not the server's own field errors, which `needs` also shows. A refusal is cleared by saving again,
   * so a Continue that refused to save while one stood would leave the cook with a message they could not clear
   * and a button that did nothing.
   */
  protected readonly blocking = computed<readonly PcValidationIssue[]>(() =>
    this.needs().filter((issue) => issue.severity === 'error' && issue.path in OWN_NEEDS),
  );

  /** Whether the step as it stands could be kept. Continue is never disabled; this decides how it is drawn. */
  protected readonly stepReady = computed(() => this.blocking().length === 0);

  protected readonly filledLines = computed(() => this.lines().filter((line) => line.text.trim() !== ''));
  protected readonly filledSteps = computed(() => this.steps().filter((step) => step.text.trim() !== ''));

  /** The lines a method step may name, in the order a cook reads them. Only lines the server already holds. */
  protected readonly namableLines = computed<readonly SubmissionLine[]>(
    () => this.submission()?.ingredientGroups.flatMap((group) => group.lines) ?? [],
  );

  /** The card the step is drawn in, whose heading takes focus when the step changes. */
  private readonly card = viewChild(PcTopicCardComponent);

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  private pictureWatch: ReturnType<typeof setTimeout> | null = null;
  private previewWatch: ReturnType<typeof setTimeout> | null = null;
  private assistWatch: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      if (this.pictureWatch !== null) clearTimeout(this.pictureWatch);
      if (this.previewWatch !== null) clearTimeout(this.previewWatch);
      if (this.assistWatch !== null) clearTimeout(this.assistWatch);
    });

    const id = this.route.snapshot.paramMap.get('id');
    void this.start(id);
    void this.loadTaxonomy();
  }

  /**
   * Moves focus to the step's heading, so the new step is announced and reading starts at its top
   * (`DESIGN-SYSTEM.md`, "The third shape: a flow"). The card's own ring shows only for keyboard focus, so a cook
   * who pressed Continue with the mouse sees nothing ringed.
   */
  private focusStep(): void {
    if (this.destroyed) return;
    afterNextRender(() => this.card()?.focusHeading(), { injector: this.injector });
  }

  /**
   * Reveals the field a problem is about and puts the cursor in it. A field on another step is reached by going
   * there first; one with no control of its own is said and nothing is moved.
   */
  private revealField(path: string): void {
    const control = FIELD_CONTROLS[path];
    if (!control || this.destroyed) return;

    const owner = STEPS.findIndex((step) =>
      step.fields.some((field) => path === field || path.startsWith(`${field}.`)),
    );
    if (owner >= 0 && owner !== this.stepIndex()) {
      this.stepIndex.set(owner);
    }

    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(`#${CSS.escape(control)}`)?.focus(), {
      injector: this.injector,
    });
  }

  // ---- Reading and writing ------------------------------------------------------------------------------

  private async start(id: string | null): Promise<void> {
    if (id === null || id === 'new') {
      // Nothing is written until the first Continue: a recipe exists when it has a name.
      this.loading.set(false);
      return;
    }

    await this.read(id);
  }

  private async read(id: string): Promise<void> {
    this.loading.set(true);
    this.problem.set(null);

    const found = await this.api.get(id);
    this.loading.set(false);

    if (!found.ok) {
      this.problem.set(found.problem);
      return;
    }

    this.take(found.value);
    void this.loadDecisions(id);
    void this.loadAssist(id);
  }

  /** Fills the form from what the server holds. The server's answer is the truth about the recipe. */
  private take(submission: Submission): void {
    this.submission.set(submission);
    this.title.set(submission.title);
    this.summary.set(submission.summary ?? '');
    this.prepMinutes.set(minutes(submission.times?.prepMinutes ?? null));
    this.cookMinutes.set(minutes(submission.times?.cookMinutes ?? null));
    this.restMinutes.set(minutes(submission.times?.restMinutes ?? null));
    this.servings.set(minutes(submission.yield?.servings ?? null));
    this.yieldText.set(submission.yield?.text ?? '');
    this.difficulty.set(submission.difficulty ? [submission.difficulty] : []);
    this.heroAssetId.set(submission.heroPicture?.assetId ?? null);
    this.galleryAssetIds.set(submission.gallery.map((picture) => picture.assetId));

    const lines = submission.ingredientGroups.flatMap((group) =>
      group.lines.map((line) => ({ id: line.id, text: line.text })),
    );
    this.lines.set(lines.length === 0 ? [{ id: null, text: '' }] : lines);

    const steps = submission.stepGroups.flatMap((group) =>
      group.steps.map((step) => ({
        id: step.id,
        text: step.text,
        minutes: step.timerSeconds === null ? null : Math.round(step.timerSeconds / 60),
        lineIds: step.ingredientLineIds,
      })),
    );
    this.steps.set(steps.length === 0 ? [{ id: null, text: '', minutes: null, lineIds: [] }] : steps);

    const chosen: Record<string, string[]> = {};
    for (const facet of FACETS) {
      chosen[facet.key] = submission.taxonomy[facet.key].map((term) => term.key);
    }
    this.terms.set(chosen);

    // The parse the server holds, so the ingredients step draws something before anything is typed.
    this.previews.set(
      submission.ingredientGroups
        .flatMap((group) => group.lines)
        .map((line) => ({ text: line.text, parse: line.parse })),
    );
  }

  /** What one save sends. Only the parts a step owns, so a step that writes the details leaves the lines alone. */
  private write(): SubmissionWrite {
    const trimmed = (value: string): string | null => (value.trim() === '' ? null : value.trim());
    const whole = (value: string): number | null => {
      const parsed = Number.parseInt(value.trim(), 10);
      return Number.isInteger(parsed) ? parsed : null;
    };

    const write: SubmissionWrite = {
      title: this.title().trim(),
      summary: trimmed(this.summary()),
      heroPictureAssetId: this.heroAssetId(),
      galleryAssetIds: this.galleryAssetIds(),
      times: {
        prepMinutes: whole(this.prepMinutes()),
        cookMinutes: whole(this.cookMinutes()),
        restMinutes: whole(this.restMinutes()),
      },
      yield: {
        text: trimmed(this.yieldText()),
        servings: whole(this.servings()),

        // Echoed back exactly as the server answered it. The form never asks for a measured batch — "2 loaves" is
        // another client's figure — and a PUT that left it out would clear it.
        batch: batchOf(this.submission()),
      },
      difficulty: this.difficulty()[0] ?? null,
      taxonomy: Object.fromEntries(FACETS.map((facet) => [facet.facet, this.terms()[facet.key] ?? []])),
      ingredientGroups: [
        {
          id: this.submission()?.ingredientGroups[0]?.id,
          lines: this.filledLines().map((line) =>
            line.id === null ? { text: line.text.trim() } : { id: line.id, text: line.text.trim() },
          ),
        },
      ],
      stepGroups: [
        {
          id: this.submission()?.stepGroups[0]?.id,
          steps: this.filledSteps().map((step) => {
            const written: StepInput = {
              text: step.text.trim(),
              timerSeconds: step.minutes === null ? null : step.minutes * 60,

              // Only lines the server already holds: a line typed in this same save has no id yet (PC-120).
              ingredientLineIds: step.lineIds.filter((id) => this.namableLines().some((line) => line.id === id)),
            };
            return step.id === null ? written : { ...written, id: step.id };
          }),
        },
      ],
    };

    return write;
  }

  /** Keeps what has been typed. True when the server took it. */
  protected async save(): Promise<boolean> {
    if (this.saving() || !this.editable()) return false;

    this.saving.set(true);
    this.problem.set(null);

    const existing = this.submission();
    const result = existing
      ? await this.api.save(existing.id, existing.version, this.write())
      : await this.api.create(this.write());

    this.saving.set(false);

    if (!result.ok) {
      this.problem.set(result.problem);
      this.said.set('');
      return false;
    }

    const created = existing === null;
    this.take(result.value);
    this.said.set('Saved. You can leave this and pick it up later.');

    if (created) {
      // The draft now has a page of its own, which is how the flow is resumed. Replaced, not pushed: "new" is not
      // a step to go back to.
      await this.router.navigate(['/submit', result.value.id], { replaceUrl: true });
    }

    return true;
  }

  protected async continue(): Promise<void> {
    const missing = this.blocking()[0];
    if (missing) {
      // Pressed early it stays put, says what the step still needs and takes the cook to it, rather than dropping
      // focus to nowhere (`DESIGN-SYSTEM.md`: Continue is never disabled).
      this.said.set(missing.message);
      this.revealField(missing.path);
      return;
    }

    if (this.editable() && !(await this.save())) return;

    this.stepIndex.update((index) => Math.min(index + 1, STEPS.length - 1));
    this.focusStep();
  }

  /** Back keeps what was typed, as Continue does: the lede promises a draft that saves as the cook goes. */
  protected async back(): Promise<void> {
    if (this.stepIndex() === 0) return;
    if (this.editable() && this.submission() !== null) await this.save();

    this.stepIndex.update((index) => Math.max(index - 1, 0));
    this.focusStep();
  }

  /** What the validation summary's own row does: reveal the field and say what is wrong with it. */
  protected showIssue(issue: PcValidationIssue): void {
    this.said.set(issue.message);
    this.revealField(issue.path);
  }

  protected async saveAndExit(): Promise<void> {
    if (this.editable() && !(await this.save())) return;
    await this.router.navigate(['/submit']);
  }

  /** Sends it to be read. Nothing becomes public: a moderator decides, and the page says so. */
  protected async send(): Promise<void> {
    const existing = this.submission();
    if (!existing || this.sending()) return;

    if (this.editable() && !(await this.save())) return;

    const saved = this.submission();
    if (!saved) return;

    this.sending.set(true);
    this.problem.set(null);

    const sent = await this.api.submit(saved.id, saved.version);
    this.sending.set(false);

    if (!sent.ok) {
      this.problem.set(sent.problem);
      return;
    }

    this.take(sent.value);
    this.said.set('Sent for review. We will tell you what we thought.');
  }

  // ---- The ingredients step -----------------------------------------------------------------------------

  protected setLine(index: number, text: string): void {
    this.lines.update((lines) => lines.map((line, at) => (at === index ? { ...line, text } : line)));
    this.schedulePreview();
  }

  protected addLine(): void {
    this.lines.update((lines) => [...lines, { id: null, text: '' }]);
  }

  protected removeLine(index: number): void {
    this.lines.update((lines) =>
      lines.length === 1 ? [{ id: null, text: '' }] : lines.filter((_, at) => at !== index),
    );
    this.schedulePreview();
  }

  /** What the parser made of the line at this place, or null before it has been read. */
  protected previewAt(index: number): LinePreview | null {
    return this.previews()[index] ?? null;
  }

  /**
   * Reads the lines again a moment after typing stops. Not per keystroke: a type-ahead is noise, and the parser is
   * the server's one reading of a line, asked for once the cook has stopped writing it.
   */
  private schedulePreview(): void {
    if (this.previewWatch !== null) clearTimeout(this.previewWatch);
    this.previewWatch = setTimeout(() => void this.preview(), 400);
  }

  private async preview(): Promise<void> {
    const texts = this.lines().map((line) => line.text.trim());
    const found = await this.api.previewLines(texts);

    // A preview that could not be made leaves the last one in place: the lines themselves are untouched, and the
    // save will read them again anyway.
    if (found.ok) this.previews.set(found.value);
  }

  // ---- The method step ----------------------------------------------------------------------------------

  protected setStepText(index: number, text: string): void {
    this.steps.update((steps) => steps.map((step, at) => (at === index ? { ...step, text } : step)));
  }

  protected setStepMinutes(index: number, value: string): void {
    const parsed = Number.parseInt(value.trim(), 10);
    const minutes = Number.isInteger(parsed) && parsed > 0 ? parsed : null;
    this.steps.update((steps) => steps.map((step, at) => (at === index ? { ...step, minutes } : step)));
  }

  protected toggleStepLine(index: number, lineId: string, used: boolean): void {
    this.steps.update((steps) =>
      steps.map((step, at) =>
        at === index
          ? { ...step, lineIds: used ? [...step.lineIds, lineId] : step.lineIds.filter((id) => id !== lineId) }
          : step,
      ),
    );
  }

  protected stepUses(index: number, lineId: string): boolean {
    return this.steps()[index]?.lineIds.includes(lineId) ?? false;
  }

  protected addStep(): void {
    this.steps.update((steps) => [...steps, { id: null, text: '', minutes: null, lineIds: [] }]);
  }

  protected removeStep(index: number): void {
    this.steps.update((steps) =>
      steps.length === 1 ? [{ id: null, text: '', minutes: null, lineIds: [] }] : steps.filter((_, at) => at !== index),
    );
  }

  // ---- The photos step ----------------------------------------------------------------------------------

  protected async upload(files: FileList): Promise<void> {
    for (const file of Array.from(files)) {
      const id = `${file.name}-${Date.now()}`;
      this.uploads.update((items) => [...items, { id, name: file.name, status: 'uploading' }]);

      // The uploader's words are the uploader's: nothing here writes alt text from the recipe's title
      // (`.claude/rules/media.md`).
      const uploaded = await this.media.uploadRecipePhoto(file, null);

      if (!uploaded.ok) {
        this.uploads.update((items) =>
          items.map((item) =>
            item.id === id
              ? {
                  ...item,
                  status: 'error',
                  errorMessage: submissionRefusal(uploaded.problem, 'It could not be uploaded.'),
                }
              : item,
          ),
        );
        continue;
      }

      this.uploads.update((items) => items.map((item) => (item.id === id ? { ...item, status: 'success' } : item)));
      this.watchPicture(uploaded.value.id, 0);
    }
  }

  protected removeUpload(id: string): void {
    this.uploads.update((items) => items.filter((item) => item.id !== id));
  }

  /**
   * Asks Media whether the picture has finished, and names it on the recipe when it has. A recipe may only name a
   * picture the pipeline has made ready, so the page waits rather than sending one the server would refuse.
   */
  private watchPicture(assetId: string, attempt: number): void {
    if (attempt >= PICTURE_POLLS) {
      this.said.set('That picture is taking a while. It will be ready in a moment; try adding it again.');
      return;
    }

    this.pictureWatch = setTimeout(async () => {
      const asset = await this.media.get(assetId);
      if (!asset.ok) return;

      if (asset.value.status === 'ready') {
        await this.namePicture(asset.value);
        return;
      }

      if (asset.value.status === 'rejected') {
        this.said.set('That picture could not be used. Try another.');
        return;
      }

      this.watchPicture(assetId, attempt + 1);
    }, PICTURE_POLL_MS);
  }

  private async namePicture(asset: MediaAsset): Promise<void> {
    if (this.heroAssetId() === null) {
      this.heroAssetId.set(asset.id);
    } else if (!this.galleryAssetIds().includes(asset.id)) {
      this.galleryAssetIds.update((ids) => [...ids, asset.id]);
    }

    await this.save();
  }

  protected async makeHero(assetId: string): Promise<void> {
    const wasHero = this.heroAssetId();
    this.heroAssetId.set(assetId);
    this.galleryAssetIds.update((ids) => [...ids.filter((id) => id !== assetId), ...(wasHero ? [wasHero] : [])]);
    await this.save();
  }

  protected async removePicture(assetId: string): Promise<void> {
    if (this.heroAssetId() === assetId) {
      this.heroAssetId.set(null);
    } else {
      this.galleryAssetIds.update((ids) => ids.filter((id) => id !== assetId));
    }

    await this.save();
  }

  // ---- The tags step ------------------------------------------------------------------------------------

  protected chosen(facetKey: string): readonly string[] {
    return this.terms()[facetKey] ?? [];
  }

  protected chooseTerms(facetKey: string, keys: readonly string[]): void {
    this.terms.update((terms) => ({ ...terms, [facetKey]: [...keys] }));
  }

  protected optionsFor(facetKey: string): readonly PcChoiceOption[] {
    return this.offered()[facetKey] ?? [];
  }

  protected async loadTaxonomy(): Promise<void> {
    this.tagsState.set('loading');
    this.tagsProblem.set(null);

    const taxonomy = await this.catalog.getTaxonomy();
    if (!taxonomy.ok) {
      this.tagsProblem.set(taxonomy.problem);
      this.tagsState.set('error');
      return;
    }

    const byKey: Record<string, readonly PcChoiceOption[]> = {};
    for (const facet of FACETS) {
      const found = taxonomy.value.facets.find((row) => row.facet === facet.facet);
      byKey[facet.key] = (found?.terms ?? []).map((term) => ({ value: term.key, label: term.name }));
    }

    this.offered.set(byKey);

    // A catalogue with no terms at all is a first use, not a failure: a deployment whose editors have added none.
    this.tagsState.set(Object.values(byKey).some((options) => options.length > 0) ? 'ready' : 'empty');
  }

  // ---- AI help with the draft (AI-04, RP.3.6) -----------------------------------------------------------

  /**
   * Whether this recipe is still being read over, so the panel draws the shape of what is coming rather than a
   * spinner (`DESIGN-SYSTEM.md`): the server's own state, never a timer of the page's.
   */
  protected readonly assistWaiting = computed(() =>
    (this.assist()?.proposals ?? []).some((proposal) => proposal.state === 'requested'),
  );

  /** Whether anything came back that the cook can act on. */
  protected readonly assistAnswered = computed(() =>
    (this.assist()?.proposals ?? []).some((proposal) => proposal.state !== 'not-requested'),
  );

  /**
   * Which words the label uses, as the server answered them. Never the page's choice: how plainly a cook is told a
   * model was involved is one answer for the whole product (`.claude/rules/ai.md`).
   */
  protected readonly assistKind = computed<PcGeneratedKind>(() => {
    const answered = (this.assist()?.proposals ?? []).find((proposal) => proposal.generatedKind !== null);
    return answered?.generatedKind === 'words' || answered?.generatedKind === 'picture'
      ? answered.generatedKind
      : 'reading';
  });

  /**
   * The provenance line under the label: the server's own, from whichever proposal answered. One line for the
   * panel, because every proposal in it came from the same run of the same build.
   */
  protected readonly assistProvenance = computed(
    () => (this.assist()?.proposals ?? []).find((proposal) => proposal.provenance !== null)?.provenance ?? '',
  );

  /** What a refused ask or accept said, in the server's own words. */
  protected readonly assistRefusal = computed(() =>
    submissionRefusal(this.assistProblem(), 'That could not be done just now.'),
  );

  /** What one proposal has in it to take, which is what decides whether its button is offered. */
  protected hasSomethingToTake(proposal: AssistProposal): boolean {
    if (proposal.state !== 'ready') return false;

    switch (proposal.kind) {
      case 'recipe.tags':
        return proposal.tags.some((tag) => tag.offered);
      case 'recipe.line-parse':
        return proposal.lines.some((line) => line.stillNeedsReading);
      default:
        return proposal.nutrition !== null;
    }
  }

  /** Reads what a model has proposed, without waiting for it: the panel fills in when it arrives. */
  private async loadAssist(recipeId: string): Promise<void> {
    const found = await this.api.assist(recipeId);
    if (!found.ok || this.destroyed) return;

    this.assist.set(found.value);

    // While an answer is still coming, read again in a moment — the AI service answers by event, so there is
    // nothing for the browser to wait on. Bounded by the same count the photos step polls Media with.
    if (found.value.proposals.some((proposal) => proposal.state === 'requested')) {
      this.watchAssist(recipeId, ASSIST_POLLS);
    }
  }

  private watchAssist(recipeId: string, left: number): void {
    if (this.assistWatch !== null) clearTimeout(this.assistWatch);
    if (left <= 0 || this.destroyed) return;

    this.assistWatch = setTimeout(() => {
      void (async () => {
        const found = await this.api.assist(recipeId);
        if (!found.ok || this.destroyed) return;

        this.assist.set(found.value);

        if (found.value.proposals.some((proposal) => proposal.state === 'requested')) {
          this.watchAssist(recipeId, left - 1);
        }
      })();
    }, ASSIST_POLL_MS);
  }

  /** Saves what is on screen, then asks for the recipe to be read over. */
  protected async askForAssist(): Promise<void> {
    const recipeId = this.submission()?.id;
    if (!recipeId || this.assistBusy() !== null) return;

    this.assistBusy.set('all');
    this.assistProblem.set(null);

    // A model must read what the cook actually wrote, not the reading the server happened to be holding.
    if (this.editable() && !(await this.save())) {
      this.assistBusy.set(null);
      return;
    }

    const version = this.submission()?.version;

    if (version === undefined || this.destroyed) {
      this.assistBusy.set(null);
      return;
    }

    const asked = await this.api.askForAssist(recipeId, version);
    if (this.destroyed) return;

    this.assistBusy.set(null);

    if (!asked.ok) {
      this.assistProblem.set(asked.problem);
      return;
    }

    this.assist.set(asked.value);
    this.said.set('Reading your recipe over.');
    this.watchAssist(recipeId, ASSIST_POLLS);
  }

  /** Takes one proposal onto the recipe, then reads the recipe back: the server's answer is the truth about it. */
  protected async acceptAssist(kind: AssistKind): Promise<void> {
    const recipeId = this.submission()?.id;
    const version = this.submission()?.version;
    if (!recipeId || version === undefined || this.assistBusy() !== null) return;

    this.assistBusy.set(kind);
    this.assistProblem.set(null);

    const accepted = await this.api.acceptAssist(recipeId, kind, version);
    if (this.destroyed) return;

    this.assistBusy.set(null);

    if (!accepted.ok) {
      this.assistProblem.set(accepted.problem);
      return;
    }

    this.assist.set(accepted.value);
    this.said.set(`${ASSIST_HEADINGS[kind]} added to your recipe.`);

    // The accept wrote the recipe, so what the form holds is a reading behind: read it again rather than guessing
    // what changed.
    await this.read(recipeId);
  }

  /** Puts one proposal aside. It writes nothing about the recipe, so nothing is read back. */
  protected async dismissAssist(kind: AssistKind): Promise<void> {
    const recipeId = this.submission()?.id;
    if (!recipeId || this.assistBusy() !== null) return;

    this.assistBusy.set(kind);
    this.assistProblem.set(null);

    const put = await this.api.dismissAssist(recipeId, kind);
    if (this.destroyed) return;

    this.assistBusy.set(null);

    if (!put.ok) {
      this.assistProblem.set(put.problem);
      return;
    }

    this.assist.set(put.value);
    this.said.set(`${ASSIST_HEADINGS[kind]} put aside.`);
  }

  // ---- What moderation said -----------------------------------------------------------------------------

  private async loadDecisions(recipeId: string): Promise<void> {
    const decided = await this.api.decisions(recipeId);
    if (!decided.ok) return;

    // Newest queueing first, and within one, oldest decision first: the whole history of this recipe.
    this.decisions.set(decided.value.items.flatMap((item) => [...item.decisions].reverse()));
  }
}

/**
 * The recipe's measured batch as the save sends it back, or null. The server's own figures, unread by the page:
 * only the words of `display` are ever shown, and those are the server's too.
 */
function batchOf(submission: Submission | null): BatchInput | null {
  const batch = submission?.yield?.batch;
  if (!batch) return null;

  const figure = (value: ParsedRational | null): RationalInput | undefined =>
    value === null ? undefined : { numerator: value.numerator, denominator: value.denominator };

  return {
    quantity: {
      kind: batch.quantity.kind,
      value: figure(batch.quantity.value),
      low: figure(batch.quantity.low),
      high: figure(batch.quantity.high),
    },
    unit: batch.unit,
    unitText: batch.unitText,
  };
}

/** A whole number as the form holds it, or '' when there is none. */
function minutes(value: number | null): string {
  return value === null ? '' : String(value);
}
