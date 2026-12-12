import { RecipeDifficulty, RecipePicture, decodeRecipePicture } from './recipe.models';

/**
 * The signed-in account's recipe box as Recipes answers it (`/api/v1/me/recipe-box`, RP.1.19, BR-03). Decoded at
 * the boundary: nothing here is trusted because a response said so.
 *
 * Every figure and word is the server's — the title an entry is named by, whether its recipe can still be read, its
 * total time, its folder's name. The page draws them and works nothing out (`.claude/rules/frontend.md`, "Data and
 * errors").
 */

/** The word `folder` takes to mean "the saves on no folder at all". */
export const UNSORTED = 'unsorted';

/** One recipe in the box. */
export interface RecipeBoxEntry {
  readonly recipeId: string;
  /** Its title: the recipe's own while it can be read, otherwise the one it was saved under. */
  readonly title: string;
  /**
   * Whether the recipe can still be read. False for one taken down, retired or gone: the entry stays, with no link
   * and no picture, and the note stays with it.
   */
  readonly available: boolean;
  readonly slug: string | null;
  readonly picture: RecipePicture | null;
  readonly totalMinutes: number | null;
  readonly difficulty: RecipeDifficulty | null;
  readonly tested: boolean;
  readonly folderId: string | null;
  readonly folderName: string | null;
  /** The account's own note, or null. Private, and never on a public page. */
  readonly note: string | null;
  readonly savedAt: string;
  /** What the next write of the note must name. */
  readonly version: number;
}

/** One page of the box, newest first; `nextCursor` is null on the last. */
export interface RecipeBoxPage {
  readonly items: readonly RecipeBoxEntry[];
  readonly nextCursor: string | null;
}

/** One shelf, with how many recipes are on it. */
export interface RecipeBoxFolder {
  readonly id: string;
  readonly name: string;
  readonly count: number;
  readonly version: number;
}

/** Every shelf the account has, and the counts shown beside them. */
export interface RecipeBoxFolders {
  readonly folders: readonly RecipeBoxFolder[];
  readonly unsortedCount: number;
  readonly savedCount: number;
}

/** What one card asks about one recipe. */
export interface RecipeBoxSaveState {
  readonly recipeId: string;
  readonly folderId: string | null;
  readonly hasNote: boolean;
}

/** The private note on a saved recipe. */
export interface RecipeBoxNote {
  readonly recipeId: string;
  readonly text: string | null;
  readonly version: number;
}

const DIFFICULTIES: readonly string[] = ['easy', 'medium', 'hard'];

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
const wholeOrNull = (value: unknown): value is number | null => value === null || whole(value);
const flag = (value: unknown): value is boolean => typeof value === 'boolean';

/** A list whose every item decodes, or null. */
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

function entry(value: unknown): RecipeBoxEntry | null {
  const body = record(value);
  if (!body) return null;

  const { recipeId, title, available, savedAt, version, tested } = body;
  const slug = orNull(body['slug']);
  const totalMinutes = orNull(body['totalMinutes']);
  const difficulty = orNull(body['difficulty']);
  const folderId = orNull(body['folderId']);
  const folderName = orNull(body['folderName']);
  const note = orNull(body['note']);

  const raw = orNull(body['picture']);
  const picture = raw === null ? null : decodeRecipePicture(raw);
  if (raw !== null && picture === null) return null;

  return text(recipeId) &&
    text(title) &&
    flag(available) &&
    flag(tested) &&
    text(savedAt) &&
    whole(version) &&
    textOrNull(slug) &&
    wholeOrNull(totalMinutes) &&
    textOrNull(folderId) &&
    textOrNull(folderName) &&
    textOrNull(note) &&
    (difficulty === null || (text(difficulty) && DIFFICULTIES.includes(difficulty)))
    ? {
        recipeId,
        title,
        available,
        slug,
        picture,
        totalMinutes,
        difficulty: difficulty as RecipeDifficulty | null,
        tested,
        folderId,
        folderName,
        note,
        savedAt,
        version,
      }
    : null;
}

export function decodeRecipeBoxEntry(value: unknown): RecipeBoxEntry | null {
  return entry(value);
}

export function decodeRecipeBoxPage(value: unknown): RecipeBoxPage | null {
  const body = record(value);
  if (!body) return null;
  const items = list(body['items'], entry);
  const nextCursor = orNull(body['nextCursor']);
  return items && textOrNull(nextCursor) ? { items, nextCursor } : null;
}

function folder(value: unknown): RecipeBoxFolder | null {
  const body = record(value);
  if (!body) return null;
  const { id, name, count, version } = body;
  return text(id) && text(name) && whole(count) && whole(version) ? { id, name, count, version } : null;
}

export function decodeRecipeBoxFolder(value: unknown): RecipeBoxFolder | null {
  return folder(value);
}

export function decodeRecipeBoxFolders(value: unknown): RecipeBoxFolders | null {
  const body = record(value);
  if (!body) return null;
  const folders = list(body['folders'], folder);
  const { unsortedCount, savedCount } = body;
  return folders && whole(unsortedCount) && whole(savedCount) ? { folders, unsortedCount, savedCount } : null;
}

function state(value: unknown): RecipeBoxSaveState | null {
  const body = record(value);
  if (!body) return null;
  const { recipeId, hasNote } = body;
  const folderId = orNull(body['folderId']);
  return text(recipeId) && flag(hasNote) && textOrNull(folderId) ? { recipeId, folderId, hasNote } : null;
}

export function decodeRecipeBoxSaveStates(value: unknown): readonly RecipeBoxSaveState[] | null {
  const body = record(value);
  if (!body) return null;
  return list(body['items'], state);
}

export function decodeRecipeBoxNote(value: unknown): RecipeBoxNote | null {
  const body = record(value);
  if (!body) return null;
  const { recipeId, version } = body;
  const noteText = orNull(body['text']);
  return text(recipeId) && whole(version) && textOrNull(noteText) ? { recipeId, text: noteText, version } : null;
}
