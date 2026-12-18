/**
 * The test kitchen's verdicts as Editorial answers them (`/api/v1/admin/cms/recipe-tests`, ED-01, RP.4.2). Decoded at
 * the boundary: nothing here is trusted because a response said so.
 *
 * Every word and figure is the server's — the state a verdict is in, worked out from its date, and whether this
 * caller may write it. The page draws them and works nothing out (`.claude/rules/frontend.md`, "Data and errors").
 */

/** Where a recipe stands with the kitchen. Two answers and no workflow: a verdict is a fact, not content. */
export type RecipeTestState = 'tested' | 'withdrawn';

export const RECIPE_TEST_STATES: readonly RecipeTestState[] = ['tested', 'withdrawn'];

const STATES: readonly string[] = RECIPE_TEST_STATES;

/** One recipe's verdict. */
export interface RecipeTest {
  readonly recipeId: string;
  /** The recipe's title as Recipes answered it when the verdict was last recorded. Untrusted text. */
  readonly recipeTitle: string;
  /** Its slug likewise — what this desk links to. */
  readonly recipeSlug: string;
  readonly state: RecipeTestState;
  /** When the kitchen marked it tested, or null once the verdict is withdrawn. */
  readonly testedAt: string | null;
  /** What the kitchen found, or null. Untrusted text. */
  readonly notes: string | null;
  /** Who last recorded it, or null once that account is gone. */
  readonly testerAccountId: string | null;
  readonly updatedAt: string;
  /** What the next write must name. */
  readonly version: number;
  /** Whether this caller may record or withdraw it — the test kitchen's alone. The server's answer. */
  readonly editable: boolean;
}

/** One recipe the kitchen may test, found by the slug on its page, with the verdict it already carries. */
export interface RecipeTestSubject {
  readonly recipeId: string;
  readonly title: string;
  /** The slug it is read at now, which a redirect may have brought us to. */
  readonly slug: string;
  /** Where it is: a draft, published, hidden, retired. Recipes' word, drawn and not judged. */
  readonly status: string;
  readonly test: RecipeTest | null;
  /** Whether this caller may record a verdict about it — the test kitchen's alone. The server's answer. */
  readonly editable: boolean;
  /**
   * When the recipe already carries the mark, as Recipes holds it, or null. A recipe can carry one with no verdict
   * of this desk's behind it, which is why this is not the same as `test`.
   */
  readonly markedAt: string | null;
}

/** A page of verdicts, newest change first; `nextCursor` is null on the last. */
export interface RecipeTestDesk {
  readonly tests: readonly RecipeTest[];
  readonly nextCursor: string | null;
}

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const textOrNull = (value: unknown): value is string | null => value === null || typeof value === 'string';
/** Undefined reads as null: an optional field the server added later is absent from an older answer. */
const orNull = (value: unknown): unknown => (value === undefined ? null : value);
const whole = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value);
const flag = (value: unknown): value is boolean => typeof value === 'boolean';

function test(value: unknown): RecipeTest | null {
  const body = record(value);
  if (!body) return null;

  const { recipeId, recipeTitle, recipeSlug, state, updatedAt, version } = body;
  const testedAt = orNull(body['testedAt']);
  const notes = orNull(body['notes']);
  const testerAccountId = orNull(body['testerAccountId']);

  return text(recipeId) &&
    text(recipeTitle) &&
    text(recipeSlug) &&
    text(state) &&
    STATES.includes(state) &&
    textOrNull(testedAt) &&
    textOrNull(notes) &&
    textOrNull(testerAccountId) &&
    text(updatedAt) &&
    whole(version) &&
    flag(body['editable'])
    ? {
        recipeId,
        recipeTitle,
        recipeSlug,
        state: state as RecipeTestState,
        testedAt,
        notes,
        testerAccountId,
        updatedAt,
        version,
        editable: body['editable'],
      }
    : null;
}

export function decodeRecipeTest(value: unknown): RecipeTest | null {
  return test(value);
}

export function decodeRecipeTestSubject(value: unknown): RecipeTestSubject | null {
  const body = record(value);
  if (!body) return null;

  const { recipeId, title, slug, status } = body;
  const raw = orNull(body['test']);
  const carried = raw === null ? null : test(raw);
  const markedAt = orNull(body['markedAt']);

  return text(recipeId) &&
    text(title) &&
    text(slug) &&
    text(status) &&
    (raw === null || carried !== null) &&
    flag(body['editable']) &&
    textOrNull(markedAt)
    ? { recipeId, title, slug, status, test: carried, editable: body['editable'], markedAt }
    : null;
}

export function decodeRecipeTestDesk(value: unknown): RecipeTestDesk | null {
  const body = record(value);
  if (!body || !Array.isArray(body['tests'])) return null;

  const tests: RecipeTest[] = [];
  for (const row of body['tests']) {
    const decoded = test(row);
    if (decoded === null) return null;
    tests.push(decoded);
  }

  return textOrNull(orNull(body['nextCursor']))
    ? { tests, nextCursor: orNull(body['nextCursor']) as string | null }
    : null;
}
