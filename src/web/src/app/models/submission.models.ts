import { RecipeDifficulty, RecipePicture, decodeRecipePicture } from './recipe.models';

/**
 * A member's own recipes as Recipes answers them (`/api/v1/me/submissions`, CM-01, RP.3.5), and what moderation has
 * decided about them as Community answers it (`/api/v1/me/moderation/decisions`). Decoded at the boundary: nothing
 * here is trusted because a response said so.
 *
 * Every figure, word and state is the server's — the total time, a step's number, whether the author may still
 * change the recipe, what a line's parse found. The page draws them and works nothing out
 * (`.claude/rules/frontend.md`, "Data and errors").
 *
 * Two fields the server sends are deliberately not decoded, because no page here shows them: the recipe's computed
 * diet and allergen tags (`tags`), which belong to a public page and are never a claim an author is shown, and
 * `publishedAt`, which the list's `updatedAt` already covers. The measured batch (`yield.batch`) **is** decoded
 * even though the form never asks for one, because a save that omitted it would clear it.
 */

/** Where a submission is in its life, as the server names it. */
export type SubmissionStatus = 'draft' | 'submitted' | 'in-review' | 'published' | 'hidden' | 'retired';

/** What a moderator decided, as the server names it. */
export type ModerationDecision = 'approved' | 'rejected' | 'changes-requested';

/** How sure the parser was about one line, as the server names it. */
export type ParseStatus = 'unparsed' | 'needs-review' | 'parsed' | 'confirmed';

/** An exact fraction, as the server sends every amount. */
export interface ParsedRational {
  readonly numerator: number;
  readonly denominator: number;
}

/** An amount or a range, with the words a cook reads written by the server. */
export interface ParsedQuantity {
  readonly kind: string;
  /** What to show. The page never formats a fraction of its own. */
  readonly display: string;
  /**
   * The exact figures behind the words. The page shows `display` and never these — they are decoded so an amount
   * the form did not ask for (a measured batch) can be sent back exactly as it came.
   */
  readonly value: ParsedRational | null;
  readonly low: ParsedRational | null;
  readonly high: ParsedRational | null;
}

/** One ingredient line read into structure. */
export interface ParsedStructure {
  readonly quantity: ParsedQuantity | null;
  /** The catalogue's unit key, or null. */
  readonly unit: string | null;
  /** The author's own word for the unit, kept beside it. */
  readonly unitText: string | null;
  /** The catalogue ingredient matched, with the word a cook reads, or null when none was. */
  readonly ingredient: { readonly key: string; readonly name: string } | null;
  readonly item: string | null;
  readonly preparation: string | null;
  readonly optional: boolean;
}

/** What the parser, or a person, made of one line. */
export interface LineParse {
  readonly status: ParseStatus;
  readonly confidence: number | null;
  /** Why the parser was unsure, as codes from its own closed list. */
  readonly reasons: readonly string[];
  readonly structure: ParsedStructure | null;
}

/** One ingredient line of a submission: the author's text, and the parse beside it. */
export interface SubmissionLine {
  readonly id: string;
  readonly text: string;
  readonly parse: LineParse;
}

/** One group of ingredients, with the lines in it. */
export interface SubmissionIngredientGroup {
  readonly id: string;
  /** The heading the author typed, or null for an unnamed group. */
  readonly name: string | null;
  readonly lines: readonly SubmissionLine[];
}

/** One step of the method. */
export interface SubmissionStep {
  readonly id: string;
  /** The number a cook reads: 1..n across the whole method, worked out by the server. */
  readonly number: number;
  readonly text: string;
  readonly picture: RecipePicture | null;
  readonly timerSeconds: number | null;
  readonly ingredientLineIds: readonly string[];
}

/** One group of the method, with the steps in it. */
export interface SubmissionStepGroup {
  readonly id: string;
  readonly name: string | null;
  readonly steps: readonly SubmissionStep[];
}

/** How long it takes: the parts entered, and the total the server worked out from them. */
export interface SubmissionTimes {
  readonly prepMinutes: number | null;
  readonly cookMinutes: number | null;
  readonly restMinutes: number | null;
  readonly totalMinutes: number;
}

/**
 * The measured batch a recipe makes — "2 loaves", "22–26 cookies". The form does not ask for one, but another
 * client may have, so the page carries it back unchanged on every save: a `PUT` clears what it omits, and a figure
 * the cook never saw must not be the thing their save destroys.
 */
export interface SubmissionBatch {
  readonly quantity: ParsedQuantity;
  readonly unit: string | null;
  readonly unitText: string | null;
}

/** What it makes. */
export interface SubmissionYield {
  readonly text: string | null;
  readonly servings: number | null;
  readonly batch: SubmissionBatch | null;
}

/** One taxonomy term the recipe carries. */
export interface SubmissionTerm {
  readonly key: string;
  readonly name: string;
  /**
   * True for a term the catalogue no longer offers. The recipe keeps it while a save sends it back and a public
   * page does not show it; once a save leaves it out it cannot be added again. The server's own name for the field.
   */
  readonly retired: boolean;
}

/** Its terms by facet, each in the author's order. */
export interface SubmissionTaxonomy {
  readonly cuisines: readonly SubmissionTerm[];
  readonly courses: readonly SubmissionTerm[];
  readonly mealTypes: readonly SubmissionTerm[];
  readonly occasions: readonly SubmissionTerm[];
  readonly seasons: readonly SubmissionTerm[];
  readonly mainIngredients: readonly SubmissionTerm[];
  readonly techniques: readonly SubmissionTerm[];
  readonly equipment: readonly SubmissionTerm[];
}

/** Something a save did that cost the author something, having done it anyway. */
export interface SubmissionWarning {
  readonly path: string;
  readonly message: string;
}

/** One of an account's own submissions, in any state. */
export interface Submission {
  readonly id: string;
  readonly title: string;
  readonly summary: string | null;
  readonly status: SubmissionStatus;
  readonly version: number;
  /** Whether its author may still change it. The server's answer; the page never reasons about states. */
  readonly editable: boolean;
  readonly times: SubmissionTimes | null;
  readonly yield: SubmissionYield | null;
  readonly difficulty: RecipeDifficulty | null;
  readonly taxonomy: SubmissionTaxonomy;
  readonly heroPicture: RecipePicture | null;
  readonly gallery: readonly RecipePicture[];
  readonly ingredientGroups: readonly SubmissionIngredientGroup[];
  readonly stepGroups: readonly SubmissionStepGroup[];
  /** The slug its public page is read by, once it has one. */
  readonly publishedSlug: string | null;
  readonly createdAt: string;
  readonly updatedAt: string;
  /** What this write cost, having done it anyway; empty on a read. */
  readonly warnings: readonly SubmissionWarning[];
}

/** One of an account's own submissions as its list shows it. */
export interface SubmissionSummary {
  readonly id: string;
  readonly title: string;
  readonly status: SubmissionStatus;
  readonly editable: boolean;
  readonly hasHeroPicture: boolean;
  readonly updatedAt: string;
  readonly publishedSlug: string | null;
}

/** What the account has left to submit, counted from its own rows by the server. */
export interface SubmissionAllowance {
  readonly draftsOpen: number;
  readonly draftLimit: number;
  readonly sentToday: number;
  readonly dailyLimit: number;
  readonly resetsAt: string;
}

/** One page of the account's own submissions, newest change first. */
export interface SubmissionPage {
  readonly items: readonly SubmissionSummary[];
  readonly nextCursor: string | null;
  readonly allowance: SubmissionAllowance;
}

/**
 * What the parser made of a line it has only been shown. Its own shape, with no `parsedAt`: nothing was written, so
 * there is no instant to name. The fields it shares with a saved line's parse mean the same thing, so a page draws
 * both with one piece of code.
 */
export interface PreviewParse {
  readonly status: ParseStatus;
  readonly confidence: number | null;
  readonly reasons: readonly string[];
  readonly structure: ParsedStructure | null;
}

/** One line's parse preview: the text as it was sent, and what the parser made of it. */
export interface LinePreview {
  readonly text: string;
  readonly parse: PreviewParse;
}

/** One decision an author reads about their own submission, as Community answers it. */
export interface AuthorDecision {
  readonly decision: ModerationDecision;
  /** The moderator's own words. Always there for a refusal and a request for changes. */
  readonly reason: string | null;
  readonly decidedAt: string;
}

/** What moderation has decided about one thing this account submitted. */
export interface AuthorModerationItem {
  readonly kind: string;
  readonly subjectService: string;
  readonly subjectId: string;
  readonly subjectVersion: number;
  readonly state: string;
  readonly decision: ModerationDecision | null;
  readonly reason: string | null;
  readonly queuedAt: string;
  readonly decidedAt: string | null;
  readonly decisions: readonly AuthorDecision[];
}

/** A page of them, newest in the queue first. */
export interface AuthorModerationPage {
  readonly items: readonly AuthorModerationItem[];
  readonly nextCursor: string | null;
}

const STATUSES: readonly string[] = ['draft', 'submitted', 'in-review', 'published', 'hidden', 'retired'];
const DECISIONS: readonly string[] = ['approved', 'rejected', 'changes-requested'];
const PARSE_STATUSES: readonly string[] = ['unparsed', 'needs-review', 'parsed', 'confirmed'];
const DIFFICULTIES: readonly string[] = ['easy', 'medium', 'hard'];

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const textOrNull = (value: unknown): value is string | null => value === null || typeof value === 'string';
const orNull = (value: unknown): unknown => (value === undefined ? null : value);
const whole = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value);
const wholeOrNull = (value: unknown): value is number | null => value === null || whole(value);
const flag = (value: unknown): value is boolean => typeof value === 'boolean';

function list<T>(value: unknown, decode: (item: unknown) => T | null): T[] | null {
  if (!Array.isArray(value)) return null;
  const items: T[] = [];
  for (const item of value) {
    const decoded = decode(item);
    if (decoded === null) return null;
    items.push(decoded);
  }
  return items;
}

function words(value: unknown): string[] | null {
  return list(value, (item) => (text(item) ? item : null));
}

function rational(value: unknown): ParsedRational | null {
  const body = record(value);
  if (!body) return null;
  const { numerator, denominator } = body;
  return whole(numerator) && whole(denominator) ? { numerator, denominator } : null;
}

function quantity(value: unknown): ParsedQuantity | null {
  const body = record(value);
  if (!body) return null;

  const { kind, display } = body;
  const parts: Record<'value' | 'low' | 'high', ParsedRational | null> = { value: null, low: null, high: null };

  for (const part of ['value', 'low', 'high'] as const) {
    const raw = orNull(body[part]);
    if (raw === null) continue;
    const figure = rational(raw);
    if (figure === null) return null;
    parts[part] = figure;
  }

  return text(kind) && text(display) ? { kind, display, ...parts } : null;
}

function ingredient(value: unknown): ParsedStructure['ingredient'] {
  const body = record(value);
  if (!body) return null;
  const { key, name } = body;
  return text(key) && text(name) ? { key, name } : null;
}

function structure(value: unknown): ParsedStructure | null {
  const body = record(value);
  if (!body) return null;

  const rawQuantity = orNull(body['quantity']);
  const amount = rawQuantity === null ? null : quantity(rawQuantity);
  if (rawQuantity !== null && amount === null) return null;

  const rawIngredient = orNull(body['ingredient']);
  const named = rawIngredient === null ? null : ingredient(rawIngredient);
  if (rawIngredient !== null && named === null) return null;

  const unit = orNull(body['unit']);
  const unitText = orNull(body['unitText']);
  const item = orNull(body['item']);
  const preparation = orNull(body['preparation']);
  const { optional } = body;

  return textOrNull(unit) && textOrNull(unitText) && textOrNull(item) && textOrNull(preparation) && flag(optional)
    ? { quantity: amount, unit, unitText, ingredient: named, item, preparation, optional }
    : null;
}

function parse(value: unknown): LineParse | null {
  const body = record(value);
  if (!body) return null;

  const { status } = body;
  const confidence = orNull(body['confidence']);
  const reasons = words(body['reasons']);

  const raw = orNull(body['structure']);
  const shape = raw === null ? null : structure(raw);
  if (raw !== null && shape === null) return null;

  return text(status) && PARSE_STATUSES.includes(status) && wholeOrNull(confidence) && reasons
    ? { status: status as ParseStatus, confidence, reasons, structure: shape }
    : null;
}

function line(value: unknown): SubmissionLine | null {
  const body = record(value);
  if (!body) return null;
  const { id, text: lineText } = body;
  const found = parse(body['parse']);
  return text(id) && text(lineText) && found ? { id, text: lineText, parse: found } : null;
}

function ingredientGroup(value: unknown): SubmissionIngredientGroup | null {
  const body = record(value);
  if (!body) return null;
  const { id } = body;
  const name = orNull(body['name']);
  const lines = list(body['lines'], line);
  return text(id) && textOrNull(name) && lines ? { id, name, lines } : null;
}

function step(value: unknown): SubmissionStep | null {
  const body = record(value);
  if (!body) return null;

  const { id, number, text: stepText } = body;
  const timerSeconds = orNull(body['timerSeconds']);
  const ingredientLineIds = words(body['ingredientLineIds']);

  const raw = orNull(body['picture']);
  const picture = raw === null ? null : decodeRecipePicture(raw);
  if (raw !== null && picture === null) return null;

  return text(id) && whole(number) && text(stepText) && wholeOrNull(timerSeconds) && ingredientLineIds
    ? { id, number, text: stepText, picture, timerSeconds, ingredientLineIds }
    : null;
}

function stepGroup(value: unknown): SubmissionStepGroup | null {
  const body = record(value);
  if (!body) return null;
  const { id } = body;
  const name = orNull(body['name']);
  const steps = list(body['steps'], step);
  return text(id) && textOrNull(name) && steps ? { id, name, steps } : null;
}

function times(value: unknown): SubmissionTimes | null {
  const body = record(value);
  if (!body) return null;
  const prepMinutes = orNull(body['prepMinutes']);
  const cookMinutes = orNull(body['cookMinutes']);
  const restMinutes = orNull(body['restMinutes']);
  const { totalMinutes } = body;
  return wholeOrNull(prepMinutes) && wholeOrNull(cookMinutes) && wholeOrNull(restMinutes) && whole(totalMinutes)
    ? { prepMinutes, cookMinutes, restMinutes, totalMinutes }
    : null;
}

function yielded(value: unknown): SubmissionYield | null {
  const body = record(value);
  if (!body) return null;
  const yieldText = orNull(body['text']);
  const servings = orNull(body['servings']);

  const raw = orNull(body['batch']);
  const measured = raw === null ? null : batch(raw);
  if (raw !== null && measured === null) return null;

  return textOrNull(yieldText) && wholeOrNull(servings) ? { text: yieldText, servings, batch: measured } : null;
}

function term(value: unknown): SubmissionTerm | null {
  const body = record(value);
  if (!body) return null;
  const { key, name, retired } = body;
  return text(key) && text(name) && flag(retired) ? { key, name, retired } : null;
}

function batch(value: unknown): SubmissionBatch | null {
  const body = record(value);
  if (!body) return null;
  const amount = quantity(body['quantity']);
  const unit = orNull(body['unit']);
  const unitText = orNull(body['unitText']);
  return amount && textOrNull(unit) && textOrNull(unitText) ? { quantity: amount, unit, unitText } : null;
}

/** Every facet, so a missing one is an answer this page does not understand rather than an empty row. */
const FACETS = [
  'cuisines',
  'courses',
  'mealTypes',
  'occasions',
  'seasons',
  'mainIngredients',
  'techniques',
  'equipment',
] as const;

function taxonomy(value: unknown): SubmissionTaxonomy | null {
  const body = record(value);
  if (!body) return null;

  const facets: Partial<Record<(typeof FACETS)[number], readonly SubmissionTerm[]>> = {};
  for (const facet of FACETS) {
    const terms = list(body[facet], term);
    if (!terms) return null;
    facets[facet] = terms;
  }

  return facets as SubmissionTaxonomy;
}

function warning(value: unknown): SubmissionWarning | null {
  const body = record(value);
  if (!body) return null;
  const { path, message } = body;
  return text(path) && text(message) ? { path, message } : null;
}

export function decodeSubmission(value: unknown): Submission | null {
  const body = record(value);
  if (!body) return null;

  const { id, title, status, version, editable, createdAt, updatedAt } = body;
  const summary = orNull(body['summary']);
  const difficulty = orNull(body['difficulty']);
  const publishedSlug = orNull(body['publishedSlug']);

  const rawTimes = orNull(body['times']);
  const howLong = rawTimes === null ? null : times(rawTimes);
  if (rawTimes !== null && howLong === null) return null;

  const rawYield = orNull(body['yield']);
  const makes = rawYield === null ? null : yielded(rawYield);
  if (rawYield !== null && makes === null) return null;

  const rawHero = orNull(body['heroPicture']);
  const hero = rawHero === null ? null : decodeRecipePicture(rawHero);
  if (rawHero !== null && hero === null) return null;

  const gallery = list(body['gallery'], decodeRecipePicture);
  const terms = taxonomy(body['taxonomy']);
  const ingredientGroups = list(body['ingredientGroups'], ingredientGroup);
  const stepGroups = list(body['stepGroups'], stepGroup);
  const warnings = list(orNull(body['warnings']) === null ? [] : body['warnings'], warning);

  return text(id) &&
    text(title) &&
    text(status) &&
    STATUSES.includes(status) &&
    whole(version) &&
    flag(editable) &&
    text(createdAt) &&
    text(updatedAt) &&
    textOrNull(summary) &&
    textOrNull(publishedSlug) &&
    (difficulty === null || (text(difficulty) && DIFFICULTIES.includes(difficulty))) &&
    gallery !== null &&
    terms !== null &&
    ingredientGroups !== null &&
    stepGroups !== null &&
    warnings !== null
    ? {
        id,
        title,
        summary,
        status: status as SubmissionStatus,
        version,
        editable,
        times: howLong,
        yield: makes,
        difficulty: difficulty as RecipeDifficulty | null,
        taxonomy: terms,
        heroPicture: hero,
        gallery,
        ingredientGroups,
        stepGroups,
        publishedSlug,
        createdAt,
        updatedAt,
        warnings,
      }
    : null;
}

function summaryOf(value: unknown): SubmissionSummary | null {
  const body = record(value);
  if (!body) return null;
  const { id, title, status, editable, hasHeroPicture, updatedAt } = body;
  const publishedSlug = orNull(body['publishedSlug']);
  return text(id) &&
    text(title) &&
    text(status) &&
    STATUSES.includes(status) &&
    flag(editable) &&
    flag(hasHeroPicture) &&
    text(updatedAt) &&
    textOrNull(publishedSlug)
    ? { id, title, status: status as SubmissionStatus, editable, hasHeroPicture, updatedAt, publishedSlug }
    : null;
}

function allowance(value: unknown): SubmissionAllowance | null {
  const body = record(value);
  if (!body) return null;
  const { draftsOpen, draftLimit, sentToday, dailyLimit, resetsAt } = body;
  return whole(draftsOpen) && whole(draftLimit) && whole(sentToday) && whole(dailyLimit) && text(resetsAt)
    ? { draftsOpen, draftLimit, sentToday, dailyLimit, resetsAt }
    : null;
}

export function decodeSubmissionPage(value: unknown): SubmissionPage | null {
  const body = record(value);
  if (!body) return null;
  const items = list(body['items'], summaryOf);
  const nextCursor = orNull(body['nextCursor']);
  const left = allowance(body['allowance']);
  return items && textOrNull(nextCursor) && left ? { items, nextCursor, allowance: left } : null;
}

function previewParse(value: unknown): PreviewParse | null {
  const body = record(value);
  if (!body) return null;

  const { status } = body;
  const confidence = orNull(body['confidence']);
  const reasons = words(body['reasons']);

  const raw = orNull(body['structure']);
  const shape = raw === null ? null : structure(raw);
  if (raw !== null && shape === null) return null;

  return text(status) && PARSE_STATUSES.includes(status) && wholeOrNull(confidence) && reasons
    ? { status: status as ParseStatus, confidence, reasons, structure: shape }
    : null;
}

export function decodeLinePreviews(value: unknown): readonly LinePreview[] | null {
  const body = record(value);
  if (!body) return null;
  return list(body['lines'], (item) => {
    const row = record(item);
    if (!row) return null;
    const { text: lineText } = row;
    const found = previewParse(row['parse']);
    return text(lineText) && found ? { text: lineText, parse: found } : null;
  });
}

function decision(value: unknown): AuthorDecision | null {
  const body = record(value);
  if (!body) return null;
  const { decision: what, decidedAt } = body;
  const reason = orNull(body['reason']);
  return text(what) && DECISIONS.includes(what) && text(decidedAt) && textOrNull(reason)
    ? { decision: what as ModerationDecision, reason, decidedAt }
    : null;
}

function moderationItem(value: unknown): AuthorModerationItem | null {
  const body = record(value);
  if (!body) return null;

  const { kind, subjectService, subjectId, subjectVersion, state, queuedAt } = body;
  const what = orNull(body['decision']);
  const reason = orNull(body['reason']);
  const decidedAt = orNull(body['decidedAt']);
  const decisions = list(body['decisions'], decision);

  return text(kind) &&
    text(subjectService) &&
    text(subjectId) &&
    whole(subjectVersion) &&
    text(state) &&
    text(queuedAt) &&
    textOrNull(decidedAt) &&
    textOrNull(reason) &&
    (what === null || (text(what) && DECISIONS.includes(what))) &&
    decisions !== null
    ? {
        kind,
        subjectService,
        subjectId,
        subjectVersion,
        state,
        decision: what as ModerationDecision | null,
        reason,
        queuedAt,
        decidedAt,
        decisions,
      }
    : null;
}

export function decodeAuthorModerationPage(value: unknown): AuthorModerationPage | null {
  const body = record(value);
  if (!body) return null;
  const items = list(body['items'], moderationItem);
  const nextCursor = orNull(body['nextCursor']);
  return items && textOrNull(nextCursor) ? { items, nextCursor } : null;
}

// ---- AI help with a draft (AI-04, RP.3.6) ------------------------------------------------------------------

/** Which piece of help it is, as the server names it. */
export type AssistKind = 'recipe.tags' | 'recipe.line-parse' | 'recipe.nutrition';

/** Where one piece of help has got to, as the server names it. */
export type AssistState = 'not-requested' | 'requested' | 'ready' | 'accepted' | 'dismissed' | 'unavailable';

/** One taxonomy term a model proposed, in the words a cook reads. */
export interface AssistTag {
  readonly facet: string;
  readonly key: string;
  readonly name: string;
  /** Whether it is still a term the recipe may be given. False for one retired since. */
  readonly offered: boolean;
}

/** One proposed reading of an ingredient line, beside the words it is a reading of. */
export interface AssistLine {
  readonly ingredientLineId: string;
  readonly text: string;
  readonly ingredientKey: string;
  readonly ingredientName: string;
  /** Whether the line is still one the parser was unsure of. False once it has changed or been settled. */
  readonly stillNeedsReading: boolean;
}

/**
 * The nutrition estimate, totalled per serving by the server and labeled an estimate.
 *
 * Every figure is the server's arithmetic — the model estimated one line at a time and totalled nothing — and
 * `linesUnknown` is why none of it is presented as complete: missing data is shown as missing, never as zero.
 */
export interface AssistNutrition {
  readonly servings: number;
  readonly linesEstimated: number;
  readonly linesUnknown: number;
  readonly kcalPerServing: number;
  readonly proteinGramsPerServing: number;
  readonly fatGramsPerServing: number;
  readonly carbohydrateGramsPerServing: number;
}

/**
 * What a model proposed about one draft. The label's words and its provenance line are the server's, so no page
 * invents either (`.claude/rules/ai.md`, "Output lifecycle and labeling").
 */
export interface AssistProposal {
  readonly kind: AssistKind;
  readonly state: AssistState;
  /** Which words `pc-generated` uses, or null while nothing has been answered. */
  readonly generatedKind: string | null;
  /** The line under the label: what answered and from which prompt version. Never the prompt itself. */
  readonly provenance: string | null;
  /** Whether it was read of the recipe as it stands, rather than of an older reading. The server's answer. */
  readonly ofCurrentVersion: boolean;
  /** Why there is nothing, as a stable code the page turns into a sentence. */
  readonly reason: string | null;
  readonly answeredAt: string | null;
  readonly tags: readonly AssistTag[];
  readonly lines: readonly AssistLine[];
  readonly nutrition: AssistNutrition | null;
}

/** Every piece of help about one draft, with what its author has left to ask for. */
export interface SubmissionAssist {
  readonly recipeId: string;
  readonly version: number;
  /** Whether the author may ask at all. The server's answer, so the page reasons about no states. */
  readonly askable: boolean;
  readonly asksToday: number;
  readonly askLimit: number;
  /** The three, always, in the order the review step shows them. */
  readonly proposals: readonly AssistProposal[];
}

const ASSIST_KINDS: readonly string[] = ['recipe.tags', 'recipe.line-parse', 'recipe.nutrition'];

const ASSIST_STATES: readonly string[] = [
  'not-requested',
  'requested',
  'ready',
  'accepted',
  'dismissed',
  'unavailable',
];

function assistTag(value: unknown): AssistTag | null {
  const body = record(value);
  if (!body) return null;
  const { facet, key, name, offered } = body;
  return text(facet) && text(key) && text(name) && flag(offered) ? { facet, key, name, offered } : null;
}

function assistLine(value: unknown): AssistLine | null {
  const body = record(value);
  if (!body) return null;
  const { ingredientLineId, text: lineText, ingredientKey, ingredientName, stillNeedsReading } = body;
  return text(ingredientLineId) &&
    text(lineText) &&
    text(ingredientKey) &&
    text(ingredientName) &&
    flag(stillNeedsReading)
    ? { ingredientLineId, text: lineText, ingredientKey, ingredientName, stillNeedsReading }
    : null;
}

function assistNutrition(value: unknown): AssistNutrition | null {
  const body = record(value);
  if (!body) return null;

  const {
    servings,
    linesEstimated,
    linesUnknown,
    kcalPerServing,
    proteinGramsPerServing,
    fatGramsPerServing,
    carbohydrateGramsPerServing,
  } = body;

  return whole(servings) &&
    whole(linesEstimated) &&
    whole(linesUnknown) &&
    whole(kcalPerServing) &&
    whole(proteinGramsPerServing) &&
    whole(fatGramsPerServing) &&
    whole(carbohydrateGramsPerServing)
    ? {
        servings,
        linesEstimated,
        linesUnknown,
        kcalPerServing,
        proteinGramsPerServing,
        fatGramsPerServing,
        carbohydrateGramsPerServing,
      }
    : null;
}

function assistProposal(value: unknown): AssistProposal | null {
  const body = record(value);
  if (!body) return null;

  const { kind, state, ofCurrentVersion } = body;
  const generatedKind = orNull(body['generatedKind']);
  const provenance = orNull(body['provenance']);
  const reason = orNull(body['reason']);
  const answeredAt = orNull(body['answeredAt']);
  const tags = list(body['tags'], assistTag);
  const lines = list(body['lines'], assistLine);

  const estimate = orNull(body['nutrition']);
  const nutrition = estimate === null ? null : assistNutrition(estimate);
  if (estimate !== null && nutrition === null) return null;

  return text(kind) &&
    ASSIST_KINDS.includes(kind) &&
    text(state) &&
    ASSIST_STATES.includes(state) &&
    flag(ofCurrentVersion) &&
    textOrNull(generatedKind) &&
    textOrNull(provenance) &&
    textOrNull(reason) &&
    textOrNull(answeredAt) &&
    tags !== null &&
    lines !== null
    ? {
        kind: kind as AssistKind,
        state: state as AssistState,
        generatedKind,
        provenance,
        ofCurrentVersion,
        reason,
        answeredAt,
        tags,
        lines,
        nutrition,
      }
    : null;
}

export function decodeSubmissionAssist(value: unknown): SubmissionAssist | null {
  const body = record(value);
  if (!body) return null;

  const { recipeId, version, askable, asksToday, askLimit } = body;
  const proposals = list(body['proposals'], assistProposal);

  return text(recipeId) && whole(version) && flag(askable) && whole(asksToday) && whole(askLimit) && proposals !== null
    ? { recipeId, version, askable, asksToday, askLimit, proposals }
    : null;
}
