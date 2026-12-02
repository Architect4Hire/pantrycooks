/**
 * The account's own preferences, as exchanged with Identity through the gateway (RP.0.7, AC-03). Decoded at the
 * boundary: nothing here is trusted because a response said so.
 *
 * Diets, allergens and disliked ingredients are sensitive (NF-09). The page keeps them in memory while the form
 * is open and nowhere else — never in `localStorage`, a query string or a URL.
 */

/** The terms and limits the form draws itself from. The server's, so the page holds no vocabulary of its own. */
export interface PreferenceOptions {
  readonly diets: readonly string[];
  readonly allergens: readonly string[];
  readonly units: readonly string[];
  readonly skillLevels: readonly string[];
  readonly maxDislikes: number;
  readonly dislikeMaxLength: number;
  readonly minHouseholdSize: number;
  readonly maxHouseholdSize: number;
  readonly storeNameMaxLength: number;
}

export interface Preferences {
  readonly diets: readonly string[];
  readonly allergens: readonly string[];
  readonly dislikes: readonly string[];
  readonly units: string;
  readonly skill: string;
  readonly householdSize: number | null;
  readonly defaultStoreName: string | null;
  /** Opaque: read, kept, and sent back with the next save. Empty until the first save. */
  readonly version: string;
  readonly updatedAt: string | null;
  readonly options: PreferenceOptions;
}

/** The whole record as the page submits it: a save replaces, it does not merge. */
export interface PreferencesEdit {
  readonly diets: readonly string[];
  readonly allergens: readonly string[];
  readonly dislikes: readonly string[];
  readonly units: string;
  readonly skill: string;
  readonly householdSize: number | null;
  readonly defaultStoreName: string | null;
  readonly version: string;
}

/** The codes the preferences page branches on. The server's own. */
export const PreferenceCodes = {
  invalid: 'account.preferences.invalid',
  conflict: 'account.preferences.conflict',
} as const;

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

function strings(value: unknown): readonly string[] | null {
  return Array.isArray(value) && value.every((item) => typeof item === 'string') ? (value as string[]) : null;
}

function count(value: unknown): number | null {
  return typeof value === 'number' && Number.isInteger(value) ? value : null;
}

function decodeOptions(value: unknown): PreferenceOptions | null {
  const body = record(value);
  if (!body) return null;

  const diets = strings(body['diets']);
  const allergens = strings(body['allergens']);
  const units = strings(body['units']);
  const skillLevels = strings(body['skillLevels']);
  const maxDislikes = count(body['maxDislikes']);
  const dislikeMaxLength = count(body['dislikeMaxLength']);
  const minHouseholdSize = count(body['minHouseholdSize']);
  const maxHouseholdSize = count(body['maxHouseholdSize']);
  const storeNameMaxLength = count(body['storeNameMaxLength']);

  return diets &&
    allergens &&
    units &&
    skillLevels &&
    maxDislikes !== null &&
    dislikeMaxLength !== null &&
    minHouseholdSize !== null &&
    maxHouseholdSize !== null &&
    storeNameMaxLength !== null
    ? {
        diets,
        allergens,
        units,
        skillLevels,
        maxDislikes,
        dislikeMaxLength,
        minHouseholdSize,
        maxHouseholdSize,
        storeNameMaxLength,
      }
    : null;
}

export function decodePreferences(value: unknown): Preferences | null {
  const body = record(value);
  if (!body) return null;

  const diets = strings(body['diets']);
  const allergens = strings(body['allergens']);
  const dislikes = strings(body['dislikes']);
  const options = decodeOptions(body['options']);
  const { units, skill, version } = body;
  const householdSize = body['householdSize'];
  const store = body['defaultStoreName'];
  const updatedAt = body['updatedAt'];

  if (!diets || !allergens || !dislikes || !options) return null;
  if (typeof units !== 'string' || typeof skill !== 'string' || typeof version !== 'string') return null;

  // The chosen unit system and skill level must be among the lists sent with them. The answer carries both, so
  // a value outside its own list is a server that disagrees with itself, not a term newly added — and a form
  // drawn from it would show no option selected and say nothing was wrong.
  if (!options.units.includes(units) || !options.skillLevels.includes(skill)) return null;
  if (householdSize !== null && householdSize !== undefined && count(householdSize) === null) return null;
  if (store !== null && store !== undefined && typeof store !== 'string') return null;
  if (updatedAt !== null && updatedAt !== undefined && typeof updatedAt !== 'string') return null;

  return {
    diets,
    allergens,
    dislikes,
    units,
    skill,
    householdSize: count(householdSize) ?? null,
    defaultStoreName: typeof store === 'string' ? store : null,
    version,
    updatedAt: typeof updatedAt === 'string' ? updatedAt : null,
    options,
  };
}
