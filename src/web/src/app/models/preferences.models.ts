/**
 * The account's preferences (RP.0.7, AC-03), as Identity's `/api/v1/me/preferences` routes exchange them. Decoded at
 * the boundary. Diets, allergens and dislikes are sensitive (NF-09): they travel in bodies only, and the browser
 * never logs, stores or puts them in a URL.
 */

export interface Preferences {
  /** 0 when nothing has been saved yet; a save names the version it was read at. */
  readonly version: number;
  readonly diets: readonly string[];
  readonly allergens: readonly string[];
  readonly dislikes: readonly string[];
  readonly skillLevel: string | null;
  readonly unitSystem: string;
  readonly householdSize: number | null;
}

/** A save: the whole record, with the version it was read at. */
export type PreferencesSave = Preferences;

export interface PreferenceChoice {
  readonly key: string;
  readonly label: string;
}

export interface PreferenceChoices {
  readonly diets: readonly PreferenceChoice[];
  readonly allergens: readonly PreferenceChoice[];
  readonly skillLevels: readonly PreferenceChoice[];
  readonly unitSystems: readonly PreferenceChoice[];
  readonly maxDislikes: number;
  readonly dislikeMaxLength: number;
  readonly minHouseholdSize: number;
  readonly maxHouseholdSize: number;
}

/** The codes the page branches on. The server's own; renaming one there is a breaking change. */
export const PreferencesCodes = {
  stale: 'account.preferences.stale.conflict',
  invalid: 'account.preferences.invalid',
} as const;

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

function strings(value: unknown): string[] | null {
  return Array.isArray(value) && value.every((item) => typeof item === 'string') ? (value as string[]) : null;
}

const wholeNumber = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value);

export function decodePreferences(value: unknown): Preferences | null {
  const body = record(value);
  if (!body) return null;
  const diets = strings(body['diets']);
  const allergens = strings(body['allergens']);
  const dislikes = strings(body['dislikes']);
  const { version, skillLevel, unitSystem, householdSize } = body;
  if (!wholeNumber(version) || !diets || !allergens || !dislikes || typeof unitSystem !== 'string') return null;
  // Both are always sent, as null when not told; a body without them is not the contract.
  if (skillLevel !== null && typeof skillLevel !== 'string') return null;
  if (householdSize !== null && !wholeNumber(householdSize)) return null;
  return { version, diets, allergens, dislikes, skillLevel, unitSystem, householdSize };
}

function choices(value: unknown): PreferenceChoice[] | null {
  if (!Array.isArray(value)) return null;
  const decoded: PreferenceChoice[] = [];
  for (const item of value) {
    const choice = record(item);
    if (!choice || typeof choice['key'] !== 'string' || typeof choice['label'] !== 'string') return null;
    decoded.push({ key: choice['key'], label: choice['label'] });
  }
  return decoded;
}

export function decodePreferenceChoices(value: unknown): PreferenceChoices | null {
  const body = record(value);
  if (!body) return null;
  const diets = choices(body['diets']);
  const allergens = choices(body['allergens']);
  const skillLevels = choices(body['skillLevels']);
  const unitSystems = choices(body['unitSystems']);
  const { maxDislikes, dislikeMaxLength, minHouseholdSize, maxHouseholdSize } = body;
  return diets &&
    allergens &&
    skillLevels &&
    unitSystems &&
    wholeNumber(maxDislikes) &&
    wholeNumber(dislikeMaxLength) &&
    wholeNumber(minHouseholdSize) &&
    wholeNumber(maxHouseholdSize)
    ? {
        diets,
        allergens,
        skillLevels,
        unitSystems,
        maxDislikes,
        dislikeMaxLength,
        minHouseholdSize,
        maxHouseholdSize,
      }
    : null;
}
