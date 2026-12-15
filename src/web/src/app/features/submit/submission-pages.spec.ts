import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome, Problem } from '../../models/account.models';
import { Taxonomy } from '../../models/catalog.models';
import { MediaAsset } from '../../models/media.models';
import {
  AssistKind,
  AssistProposal,
  AuthorModerationPage,
  LinePreview,
  Submission,
  SubmissionAssist,
  SubmissionPage,
  SubmissionSummary,
} from '../../models/submission.models';
import { CatalogApiService } from '../../services/catalog-api.service';
import { MediaApiService } from '../../services/media-api.service';
import { SubmissionsApiService } from '../../services/submissions-api.service';
import { SubmissionFlowComponent } from './flow/submission-flow.component';
import { SubmissionsComponent } from './submissions.component';

const DRAFT: Submission = {
  id: 'r1',
  title: 'My banana bread',
  summary: 'The one I make every week.',
  status: 'draft',
  version: 3,
  editable: true,
  times: { prepMinutes: 10, cookMinutes: 50, restMinutes: null, totalMinutes: 60 },
  yield: {
    text: 'One loaf',
    servings: 8,

    // A measured batch the form never asks for: another client set it, and a save must not clear it.
    batch: {
      quantity: { kind: 'amount', display: '1', value: { numerator: 1, denominator: 1 }, low: null, high: null },
      unit: null,
      unitText: 'loaf',
    },
  },
  difficulty: 'easy',
  taxonomy: {
    cuisines: [{ key: 'italian', name: 'Italian', retired: false }],
    courses: [],
    mealTypes: [],
    occasions: [],
    seasons: [],
    mainIngredients: [],
    techniques: [],
    equipment: [],
  },
  heroPicture: null,
  gallery: [],
  ingredientGroups: [
    {
      id: 'g1',
      name: null,
      lines: [
        {
          id: 'l1',
          text: '2 cups flour',
          parse: {
            status: 'parsed',
            confidence: 90,
            reasons: [],
            structure: {
              quantity: {
                kind: 'amount',
                display: '2',
                value: { numerator: 2, denominator: 1 },
                low: null,
                high: null,
              },
              unit: 'cup',
              unitText: 'cups',
              ingredient: { key: 'flour', name: 'Flour' },
              item: 'flour',
              preparation: null,
              optional: false,
            },
          },
        },
      ],
    },
  ],
  stepGroups: [
    {
      id: 's1',
      name: null,
      steps: [{ id: 'st1', number: 1, text: 'Mix it.', picture: null, timerSeconds: null, ingredientLineIds: ['l1'] }],
    },
  ],
  publishedSlug: null,
  createdAt: '2026-12-10T09:00:00Z',
  updatedAt: '2026-12-11T09:00:00Z',
  warnings: [],
};

const SENT: Submission = { ...DRAFT, status: 'submitted', version: 4, editable: false };

const REFUSED: Submission = { ...DRAFT, status: 'hidden', version: 5, editable: false };

const SUMMARY: SubmissionSummary = {
  id: 'r1',
  title: 'My banana bread',
  status: 'draft',
  editable: true,
  hasHeroPicture: false,
  updatedAt: '2026-12-11T09:00:00Z',
  publishedSlug: null,
};

const PAGE: SubmissionPage = {
  items: [SUMMARY],
  nextCursor: null,
  allowance: { draftsOpen: 1, draftLimit: 20, sentToday: 0, dailyLimit: 10, resetsAt: '2026-12-12T09:00:00Z' },
};

const DECIDED: AuthorModerationPage = {
  items: [
    {
      kind: 'recipe-submission',
      subjectService: 'recipes',
      subjectId: 'r1',
      subjectVersion: 4,
      state: 'rejected',
      decision: 'rejected',
      reason: 'The method is two words long.',
      queuedAt: '2026-12-11T09:00:00Z',
      decidedAt: '2026-12-11T10:00:00Z',
      decisions: [{ decision: 'rejected', reason: 'The method is two words long.', decidedAt: '2026-12-11T10:00:00Z' }],
    },
  ],
  nextCursor: null,
};

const NOTHING_DECIDED: AuthorModerationPage = { items: [], nextCursor: null };

const TAXONOMY: Taxonomy = {
  locale: 'en-US',
  facets: [
    { facet: 'cuisine', terms: [{ key: 'italian', name: 'Italian' }] },
    { facet: 'course', terms: [] },
    { facet: 'meal-type', terms: [] },
    { facet: 'occasion', terms: [] },
    { facet: 'season', terms: [] },
    { facet: 'main-ingredient', terms: [] },
    { facet: 'technique', terms: [] },
    { facet: 'equipment', terms: [] },
  ],
};

const PREVIEW: readonly LinePreview[] = [
  {
    text: '2 tbsp olive oil',
    parse: {
      status: 'parsed',
      confidence: 95,
      reasons: [],
      structure: {
        quantity: { kind: 'amount', display: '2', value: { numerator: 2, denominator: 1 }, low: null, high: null },
        unit: 'tbsp',
        unitText: 'tbsp',
        ingredient: { key: 'olive-oil', name: 'Olive oil' },
        item: 'olive oil',
        preparation: null,
        optional: false,
      },
    },
  },
];

const READY_PICTURE: MediaAsset = {
  id: 'p1',
  purpose: 'recipe-photo',
  status: 'ready',
  altText: 'A loaf on a board.',
  width: 2400,
  height: 1800,
  rejectionReason: null,
};

/** Three proposals nobody has asked for, which is what a draft reads as until its author asks (RP.3.6). */
const NO_HELP_ASKED: SubmissionAssist = {
  recipeId: 'd1',
  version: 3,
  askable: true,
  asksToday: 0,
  askLimit: 30,
  proposals: [untouched('recipe.tags'), untouched('recipe.line-parse'), untouched('recipe.nutrition')],
};

/** The tags read over and answered; the other two had nothing to ask about. */
const HELP_ASKED: SubmissionAssist = {
  ...NO_HELP_ASKED,
  asksToday: 3,
  proposals: [
    {
      ...untouched('recipe.tags'),
      state: 'ready',
      generatedKind: 'reading',
      provenance: 'fake-model, prompt recipe.tags 1.0.0',
      answeredAt: '2026-12-15T10:00:00Z',
      tags: [{ facet: 'cuisine', key: 'italian', name: 'Italian', offered: true }],
    },
    {
      ...untouched('recipe.line-parse'),
      state: 'unavailable',
      reason: 'recipes.assist.no_lines_need_reading',
    },
    {
      ...untouched('recipe.nutrition'),
      state: 'unavailable',
      reason: 'recipes.assist.servings_missing',
    },
  ],
};

/** The tags taken onto the recipe. */
const HELP_TAKEN: SubmissionAssist = {
  ...HELP_ASKED,
  proposals: HELP_ASKED.proposals.map((proposal) =>
    proposal.kind === 'recipe.tags' ? { ...proposal, state: 'accepted' as const } : proposal,
  ),
};

function untouched(kind: AssistKind): AssistProposal {
  return {
    kind,
    state: 'not-requested',
    generatedKind: null,
    provenance: null,
    ofCurrentVersion: true,
    reason: null,
    answeredAt: null,
    tags: [],
    lines: [],
    nutrition: null,
  };
}

const ok = <T>(value: T): Outcome<T> => ({ ok: true, value });

function refused(
  status: number,
  code: string,
  title: string,
  fieldErrors: Record<string, string[]> = {},
  retry: Problem['retry'] = status === 409 ? 'reread' : 'none',
): Outcome<never> {
  const problem: Problem = { status, code, title, fieldErrors, retry };
  return { ok: false, problem };
}

const settle = () => new Promise((resolve) => setTimeout(resolve));

describe('writing a recipe (RP.3.5)', () => {
  let api: jasmine.SpyObj<SubmissionsApiService>;
  let media: jasmine.SpyObj<MediaApiService>;
  let catalog: jasmine.SpyObj<CatalogApiService>;
  let harness: RouterTestingHarness;

  const page = () => harness.routeNativeElement as HTMLElement;
  const text = () => page().textContent?.replace(/\s+/g, ' ') ?? '';
  const render = async () => {
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    await settle();
    harness.detectChanges();
  };
  const button = (label: string) =>
    [...page().querySelectorAll<HTMLButtonElement>('button')].find(
      (candidate) => candidate.textContent?.trim() === label,
    )!;
  const press = async (label: string) => {
    button(label).click();
    await render();
  };
  const open = async (url: string) => {
    await harness.navigateByUrl(url);
    await render();
  };

  beforeEach(async () => {
    api = jasmine.createSpyObj<SubmissionsApiService>('SubmissionsApiService', [
      'list',
      'get',
      'create',
      'save',
      'submit',
      'previewLines',
      'decisions',
      'assist',
      'askForAssist',
      'acceptAssist',
      'dismissAssist',
    ]);
    api.list.and.resolveTo(ok(PAGE));
    api.get.and.resolveTo(ok(DRAFT));
    api.create.and.resolveTo(ok(DRAFT));
    api.save.and.resolveTo(ok(DRAFT));
    api.submit.and.resolveTo(ok(SENT));
    api.previewLines.and.resolveTo(ok(PREVIEW));
    api.decisions.and.resolveTo(ok(NOTHING_DECIDED));
    api.assist.and.resolveTo(ok(NO_HELP_ASKED));
    api.askForAssist.and.resolveTo(ok(HELP_ASKED));
    api.acceptAssist.and.resolveTo(ok(HELP_TAKEN));
    api.dismissAssist.and.resolveTo(ok(NO_HELP_ASKED));

    media = jasmine.createSpyObj<MediaApiService>('MediaApiService', ['uploadRecipePhoto', 'get']);
    media.uploadRecipePhoto.and.resolveTo(ok(READY_PICTURE));
    media.get.and.resolveTo(ok(READY_PICTURE));

    catalog = jasmine.createSpyObj<CatalogApiService>('CatalogApiService', ['getTaxonomy']);
    catalog.getTaxonomy.and.resolveTo(ok(TAXONOMY));

    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'submit', component: SubmissionsComponent },
          { path: 'submit/new', component: SubmissionFlowComponent },
          { path: 'submit/:id', component: SubmissionFlowComponent },
        ]),
        { provide: SubmissionsApiService, useValue: api },
        { provide: MediaApiService, useValue: media },
        { provide: CatalogApiService, useValue: catalog },
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  // ---- The library ---------------------------------------------------------------------------------------

  it('lists the account’s own recipes with the state the server gave', async () => {
    await open('/submit');

    expect(api.list).toHaveBeenCalled();
    expect(text()).toContain('My banana bread');
    expect(text()).toContain('Draft');
    expect(text()).toContain('Carry on writing');
  });

  it('shows the moderator’s words from Community beside the state from Recipes', async () => {
    api.decisions.and.resolveTo(ok(DECIDED));
    await open('/submit');

    // Two services, one page: Recipes says where the recipe stands, Community says why (PC-305).
    expect(text()).toContain('Not published');
    expect(text()).toContain('The method is two words long.');
  });

  it('still shows every recipe when the reasons could not be read', async () => {
    api.decisions.and.resolveTo(refused(503, 'service.unavailable', 'Community is not answering.'));
    await open('/submit');

    expect(text()).toContain('My banana bread');
    expect(text()).toContain('Draft');
  });

  it('says in the server’s own figures when no more recipes may be started', async () => {
    api.list.and.resolveTo(ok({ ...PAGE, allowance: { ...PAGE.allowance, draftsOpen: 20, draftLimit: 20 } }));
    await open('/submit');

    expect(text()).toContain('You have 20 recipes started and not sent');
    expect(text()).not.toContain('Write a recipe');
  });

  it('offers somewhere to start when the account has written nothing', async () => {
    api.list.and.resolveTo(ok({ ...PAGE, items: [] }));
    await open('/submit');

    expect(text()).toContain('You have not written a recipe yet');
  });

  // ---- The flow ------------------------------------------------------------------------------------------

  it('writes nothing until the first step is finished, and then keeps the draft', async () => {
    await open('/submit/new');

    expect(api.create).not.toHaveBeenCalled();
    expect(text()).toContain('The recipe');

    const title = page().querySelector<HTMLInputElement>('#submit-title')!;
    title.value = 'My banana bread';
    title.dispatchEvent(new Event('input'));
    await render();

    await press('Continue');

    expect(api.create).toHaveBeenCalled();
    expect(api.create.calls.mostRecent().args[0].title).toBe('My banana bread');
    expect(text()).toContain('Ingredients');
  });

  it('stays on the step and says what it needs when Continue is pressed early', async () => {
    await open('/submit/new');

    await press('Continue');

    expect(api.create).not.toHaveBeenCalled();
    expect(text()).toContain('Give your recipe a name');
    expect(text()).toContain('The recipe');
  });

  it('resumes a draft the server already holds, on every step', async () => {
    await open('/submit/r1');

    expect(api.get).toHaveBeenCalledWith('r1');
    expect(page().querySelector<HTMLInputElement>('#submit-title')!.value).toBe('My banana bread');
    expect(page().querySelector<HTMLInputElement>('#submit-prep')!.value).toBe('10');

    // The total is the server's arithmetic, drawn as it arrived.
    expect(text()).toContain('60 min');

    await press('Continue');
    expect(page().querySelector<HTMLInputElement>('#submit-line-0')!.value).toBe('2 cups flour');

    await press('Continue');
    expect(page().querySelector<HTMLTextAreaElement>('#submit-step-0')!.value).toBe('Mix it.');
  });

  it('reads each ingredient line with the server’s own parser and shows what it found', async () => {
    await open('/submit/r1');
    await press('Continue');

    const line = page().querySelector<HTMLInputElement>('#submit-line-0')!;
    line.value = '2 tbsp olive oil';
    line.dispatchEvent(new Event('input'));

    // Not per keystroke: the preview is asked for once typing has stopped.
    expect(api.previewLines).not.toHaveBeenCalled();
    await new Promise((resolve) => setTimeout(resolve, 500));
    await render();

    expect(api.previewLines).toHaveBeenCalledWith(['2 tbsp olive oil']);
    expect(text()).toContain('Understood');
    expect(text()).toContain('Olive oil');
  });

  it('says a line it could not read rather than guessing at it', async () => {
    api.previewLines.and.resolveTo(
      ok([
        {
          text: 'a handful of something',
          parse: { status: 'needs-review', confidence: 40, reasons: ['no-ingredient'], structure: null },
        },
      ]),
    );
    await open('/submit/r1');
    await press('Continue');

    const line = page().querySelector<HTMLInputElement>('#submit-line-0')!;
    line.value = 'a handful of something';
    line.dispatchEvent(new Event('input'));
    await new Promise((resolve) => setTimeout(resolve, 500));
    await render();

    expect(text()).toContain('We will check this one');
  });

  it('offers only the tags Catalog answered with', async () => {
    await open('/submit/r1');
    await press('Continue');
    await press('Continue');
    await press('Continue');
    await press('Continue');

    expect(catalog.getTaxonomy).toHaveBeenCalled();
    expect(text()).toContain('Cuisine');
    expect(text()).toContain('Italian');

    // A facet Catalog offered nothing for is not drawn as an empty row.
    expect(text()).not.toContain('Occasion');
  });

  it('sends the recipe and then says a moderator has it, with nothing published', async () => {
    await open('/submit/r1');
    for (let step = 0; step < 5; step++) await press('Continue');

    expect(text()).toContain('Read it over');
    await press('Send it to be read');

    expect(api.submit).toHaveBeenCalledWith('r1', DRAFT.version);
    expect(text()).toContain('In review');

    // With the moderators, so no longer the author's to change: the server said so, and the page obeys it.
    expect(button('Send it to be read')).toBeUndefined();
  });

  // ---- AI help with the draft (AI-04, RP.3.6) ------------------------------------------------------------

  it('offers to read the recipe over, and saves what was typed before asking', async () => {
    await open('/submit/r1');
    for (let step = 0; step < 5; step++) await press('Continue');

    expect(text()).toContain('Want a hand?');
    await press('Read my recipe over');

    // Saved first: a model must read what the cook actually wrote, not the reading the server was holding.
    expect(api.save).toHaveBeenCalled();
    expect(api.askForAssist).toHaveBeenCalledWith('r1', DRAFT.version);
  });

  it('draws what came back under the label and the provenance the server gave', async () => {
    api.assist.and.resolveTo(ok(HELP_ASKED));
    await open('/submit/r1');
    for (let step = 0; step < 5; step++) await press('Continue');

    // The label's words and its line are the server's; no page invents either.
    expect(text()).toContain('Read by AI');
    expect(text()).toContain('fake-model, prompt recipe.tags 1.0.0');
    expect(text()).toContain('Italian');

    // A kind there was nothing to ask about says what to do instead, rather than showing a blank.
    expect(text()).toContain('Say how many it serves');
    expect(text()).toContain('We understood every ingredient line');
  });

  it('takes a proposal only when the cook says so, and reads the recipe back after', async () => {
    api.assist.and.resolveTo(ok(HELP_ASKED));
    await open('/submit/r1');
    for (let step = 0; step < 5; step++) await press('Continue');

    // Nothing has been written: a proposal is beside the recipe until it is taken.
    expect(api.acceptAssist).not.toHaveBeenCalled();

    await press('Add these tags');

    expect(api.acceptAssist).toHaveBeenCalledWith('r1', 'recipe.tags', DRAFT.version);

    // The accept wrote the recipe, so the form reads it again rather than guessing what changed.
    expect(api.get).toHaveBeenCalledTimes(2);
  });

  it('offers nothing to take for a kind that came back empty-handed', async () => {
    api.assist.and.resolveTo(ok(HELP_ASKED));
    await open('/submit/r1');
    for (let step = 0; step < 5; step++) await press('Continue');

    // The two that had nothing to ask about have nothing to accept or put aside either.
    expect(button('Use these readings')).toBeUndefined();
    expect(button('Keep this estimate')).toBeUndefined();
  });

  it('says what a refused ask said, in the server’s own words', async () => {
    api.askForAssist.and.resolveTo(
      refused(429, 'recipes.assist.allowance.exhausted', 'You have asked as much as PantryCooks does in a day.'),
    );

    await open('/submit/r1');
    for (let step = 0; step < 5; step++) await press('Continue');
    await press('Read my recipe over');

    expect(text()).toContain('You have asked as much as PantryCooks does in a day.');
  });

  it('offers no help at all for a recipe the author can no longer change', async () => {
    api.get.and.resolveTo(ok(SENT));
    api.assist.and.resolveTo(ok({ ...NO_HELP_ASKED, askable: false }));
    await open('/submit/r1');
    for (let step = 0; step < 5; step++) await press('Continue');

    expect(text()).not.toContain('Want a hand?');
    expect(button('Read my recipe over')).toBeUndefined();
  });

  it('shows a refused recipe as read-only, with what the moderators asked for', async () => {
    api.get.and.resolveTo(ok(REFUSED));
    api.decisions.and.resolveTo(ok(DECIDED));
    await open('/submit/r1');

    expect(text()).toContain('Not published');
    expect(text()).toContain('The method is two words long.');
    expect(page().querySelector<HTMLInputElement>('#submit-title')!.disabled).toBeTrue();
    expect(button('Save and exit')).toBeUndefined();
  });

  it('says what the server refused about a field, in the server’s words', async () => {
    api.save.and.resolveTo(
      refused(400, 'recipes.recipe.invalid', 'That is not a recipe PantryCooks can keep.', {
        title: ['The title is longer than PantryCooks keeps.'],
      }),
    );
    await open('/submit/r1');

    await press('Continue');

    expect(text()).toContain('The title is longer than PantryCooks keeps.');
    expect(text()).toContain('The recipe');
  });

  it('moves focus to the step when the step changes', async () => {
    await open('/submit/r1');

    await press('Continue');
    expect(document.activeElement?.textContent?.trim()).toBe('Ingredients');

    await press('Back');
    expect(document.activeElement?.textContent?.trim()).toBe('The recipe');
  });

  it('keeps what was typed when the cook goes back', async () => {
    await open('/submit/r1');

    const title = page().querySelector<HTMLInputElement>('#submit-title')!;
    title.value = 'A better name';
    title.dispatchEvent(new Event('input'));
    await render();

    await press('Continue');
    api.save.calls.reset();

    await press('Back');

    // The lede promises a draft that saves as the cook goes, and Back is going.
    expect(api.save).toHaveBeenCalled();
  });

  it('takes the cook to the field a refusal is about', async () => {
    await open('/submit/new');

    await press('Continue');

    expect(document.activeElement?.id).toBe('submit-title');
  });

  it('does not let one step’s refusal hold up another', async () => {
    api.save.and.resolveTo(
      refused(400, 'recipes.recipe.invalid', 'That is not a recipe PantryCooks can keep.', {
        'times.cookMinutes': ['A cook time is a whole number of minutes.'],
      }),
    );
    await open('/submit/r1');

    // Refused on the details step, where the field is, and said there.
    await press('Continue');
    expect(text()).toContain('A cook time is a whole number of minutes.');

    // Once the save succeeds the cook moves on, and the ingredients step says nothing about a cook time.
    api.save.and.resolveTo(ok(DRAFT));
    await press('Continue');
    expect(text()).toContain('Ingredients');
    expect(text()).not.toContain('A cook time is a whole number of minutes.');
  });

  it('carries a measured batch back unchanged, because a save would otherwise clear it', async () => {
    await open('/submit/r1');
    await press('Continue');

    expect(api.save.calls.mostRecent().args[2].yield?.batch?.unitText).toBe('loaf');
  });

  it('reads a recipe that carries a taxonomy term', async () => {
    await open('/submit/r1');

    // The field is `retired`, as the server sends it. A decoder that wanted `offered` would answer null for the
    // whole recipe, and the form would open empty on a draft the cook had already written.
    expect(page().querySelector<HTMLInputElement>('#submit-title')!.value).toBe('My banana bread');

    // And the term reaches the tags step, chosen.
    for (let step = 0; step < 4; step++) await press('Continue');
    expect(page().querySelector<HTMLInputElement>('#cuisines-italian')!.checked).toBeTrue();
  });

  it('says when the tags could not be read, and offers the read again', async () => {
    catalog.getTaxonomy.and.resolveTo(refused(503, 'service.unavailable', 'Catalog is not answering.', {}, 'later'));
    await open('/submit/r1');
    for (let step = 0; step < 4; step++) await press('Continue');

    expect(text()).toContain('Catalog is not answering.');
    expect(button('Try again')).toBeDefined();
  });

  it('names a picture on the recipe only once Media has finished it', async () => {
    await open('/submit/r1');
    for (let step = 0; step < 3; step++) await press('Continue');

    expect(text()).toContain('Photos');

    const file = new File([new Uint8Array([1, 2, 3])], 'loaf.jpg', { type: 'image/jpeg' });
    const input = page().querySelector<HTMLInputElement>('pc-uploader input[type=file]')!;
    Object.defineProperty(input, 'files', { value: [file] });
    input.dispatchEvent(new Event('change'));
    await render();

    expect(media.uploadRecipePhoto).toHaveBeenCalled();

    // The pipeline answers 202 and the renditions come later, so the page waits before naming it.
    await new Promise((resolve) => setTimeout(resolve, 1700));
    await render();

    expect(media.get).toHaveBeenCalledWith('p1');
    expect(api.save.calls.mostRecent().args[2].heroPictureAssetId).toBe('p1');
  });
});
