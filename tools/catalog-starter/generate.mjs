// Builds the Catalog service's starter catalogue (RP.0.9) from ingredients.mjs and USDA FoodData Central SR Legacy.
//
//   node tools/catalog-starter/generate.mjs <path to the extracted FoodData_Central_sr_legacy_food_csv_2018-04 folder>
//
// For each ingredient with an SR Legacy description it finds that food's FDC id (the nutrition link) and the first
// portion measured in a US volume (cup, then tablespoon, teaspoon, fluid ounce), and records the density as the editor
// screen would: grams for an amount of a unit, citing the food and the portion. A description that is not an exact SR
// Legacy description stops the run: nothing is guessed. The allergen review is expanded into one row per allergen
// with its source, so every flag in the output names where it came from. See README.md.

import { readFileSync, writeFileSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

import ingredients, { W, P } from './ingredients.mjs';

const VERSION = '2026.12.1';
const LOCALE = 'en-US';
const OUTPUT = join(
  dirname(fileURLToPath(import.meta.url)),
  '../../src/Services/Catalog/PantryCooks.Catalog.Domain/Managers/Starter/starter-catalogue.json',
);

// The nine major food allergens of FD&C Act §201(qq), as Identity's preferences key them (PC-41).
const ALLERGENS = ['milk', 'eggs', 'fish', 'crustacean-shellfish', 'tree-nuts', 'peanuts', 'wheat', 'soybeans', 'sesame'];

const AISLES = [
  'produce', 'meat-seafood', 'dairy-eggs', 'bakery', 'baking', 'spices', 'oils-condiments', 'canned-jarred',
  'pasta-grains', 'nuts-seeds-dried-fruit', 'frozen', 'beverages', 'other',
];

const CONTAINS_CITATION =
  'Is, or is made from, a major food allergen named in FD&C Act §201(qq) (FALCPA 2004; FASTER Act 2021).';
const WHOLE_FOOD_CITATION =
  'PantryCooks starter catalogue review (2026-12): a single-ingredient whole food that is not, and is not made from, ' +
  'this major food allergen (FD&C Act §201(qq)). Cross-contact is not assessed.';

// SR Legacy measure units for US volume, by id and by the words a portion's modifier starts with.
const VOLUME_UNITS = [
  { unit: 'cup', ids: ['1000'], words: /^cups?\b/i },
  { unit: 'tbsp', ids: ['1001'], words: /^(tbsp|tablespoons?)\b/i },
  { unit: 'tsp', ids: ['1002'], words: /^(tsp|teaspoons?)\b/i },
  { unit: 'fl-oz', ids: ['1009'], words: /^fl oz\b/i },
];

function parseCsv(text) {
  const rows = [];
  let row = [];
  let field = '';
  let quoted = false;
  for (let index = 0; index < text.length; index++) {
    const character = text[index];
    if (quoted) {
      if (character === '"' && text[index + 1] === '"') {
        field += '"';
        index++;
      } else if (character === '"') {
        quoted = false;
      } else {
        field += character;
      }
    } else if (character === '"') {
      quoted = true;
    } else if (character === ',') {
      row.push(field);
      field = '';
    } else if (character === '\n' || character === '\r') {
      if (character === '\r' && text[index + 1] === '\n') index++;
      row.push(field);
      rows.push(row);
      row = [];
      field = '';
    } else {
      field += character;
    }
  }
  if (field.length > 0 || row.length > 0) {
    row.push(field);
    rows.push(row);
  }
  const [header, ...body] = rows;
  return body.filter((cells) => cells.length === header.length).map((cells) => Object.fromEntries(header.map((name, i) => [name, cells[i]])));
}

function splitTerm(term) {
  const [singular, plural] = term.split('|');
  return { locale: LOCALE, singular, plural: plural ?? null };
}

const folder = process.argv[2];
if (!folder) {
  console.error('Usage: node tools/catalog-starter/generate.mjs <extracted SR Legacy CSV folder>');
  process.exit(2);
}

const foods = parseCsv(readFileSync(join(folder, 'food.csv'), 'utf8'));
const portions = parseCsv(readFileSync(join(folder, 'food_portion.csv'), 'utf8'));

const foodsByDescription = new Map();
for (const food of foods) {
  const ids = foodsByDescription.get(food.description) ?? [];
  ids.push(food.fdc_id);
  foodsByDescription.set(food.description, ids);
}

const portionsByFood = new Map();
for (const portion of portions) {
  const list = portionsByFood.get(portion.fdc_id) ?? [];
  list.push(portion);
  portionsByFood.set(portion.fdc_id, list);
}
for (const list of portionsByFood.values()) list.sort((a, b) => Number(a.seq_num) - Number(b.seq_num));

function volumePortion(fdcId) {
  const list = portionsByFood.get(fdcId) ?? [];
  for (const { unit, ids, words } of VOLUME_UNITS) {
    const portion = list.find((candidate) => ids.includes(candidate.measure_unit_id) || words.test(candidate.modifier.trim()));
    if (portion && Number(portion.gram_weight) > 0 && Number(portion.amount) > 0) return { unit, portion };
  }
  return null;
}

const problems = [];
const keys = new Set();
const output = [];

for (const entry of ingredients) {
  if (keys.has(entry.key)) problems.push(`${entry.key}: key used twice`);
  keys.add(entry.key);
  if (!AISLES.includes(entry.aisle)) problems.push(`${entry.key}: unknown aisle ${entry.aisle}`);
  if (![W, P].includes(entry.review)) problems.push(`${entry.key}: unknown review ${entry.review}`);
  for (const allergen of entry.contains) {
    if (!ALLERGENS.includes(allergen)) problems.push(`${entry.key}: unknown allergen ${allergen}`);
  }

  let density = null;
  const nutrition = [];
  if (entry.fdcDescription) {
    const ids = foodsByDescription.get(entry.fdcDescription);
    if (!ids) {
      problems.push(`${entry.key}: no SR Legacy food is described "${entry.fdcDescription}"`);
    } else if (ids.length > 1) {
      problems.push(`${entry.key}: "${entry.fdcDescription}" names ${ids.length} foods`);
    } else {
      const fdcId = ids[0];
      nutrition.push({ source: 'usda-fdc', externalId: fdcId });
      const found = volumePortion(fdcId);
      if (found) {
        const { unit, portion } = found;
        const measure = [portion.amount, portion.modifier.trim()].filter(Boolean).join(' ');
        density = {
          grams: Number(portion.gram_weight),
          amount: Number(portion.amount),
          unit,
          citation: `USDA FoodData Central, SR Legacy (April 2018), FDC ${fdcId} "${entry.fdcDescription}": ${measure} = ${portion.gram_weight} g.`,
        };
      }
    }
  }

  const allergens = [];
  for (const allergen of ALLERGENS) {
    if (entry.contains.includes(allergen)) {
      allergens.push({ key: allergen, status: 'contains', source: 'regulatory-list', citation: CONTAINS_CITATION });
    } else if (entry.review === W) {
      allergens.push({ key: allergen, status: 'does-not-contain', source: 'editor-review', citation: WHOLE_FOOD_CITATION });
    }
  }

  output.push({
    key: entry.key,
    aisle: entry.aisle,
    names: [{ locale: LOCALE, singular: entry.singular, plural: entry.plural }],
    synonyms: entry.synonyms.map(splitTerm),
    density,
    allergens,
    nutrition,
  });
}

if (problems.length > 0) {
  console.error(problems.join('\n'));
  process.exit(1);
}

const document = {
  version: VERSION,
  locale: LOCALE,
  source:
    'Ingredients, names, synonyms, aisles and allergen reviews: written for PantryCooks (tools/catalog-starter/ingredients.mjs). ' +
    'Densities and nutrition links: USDA FoodData Central, SR Legacy (April 2018), public domain under CC0 1.0 ' +
    '(U.S. Department of Agriculture, Agricultural Research Service. FoodData Central. fdc.nal.usda.gov).',
  ingredients: output,
};

writeFileSync(OUTPUT, JSON.stringify(document, null, 2) + '\n');
const withDensity = output.filter((entry) => entry.density).length;
const withNutrition = output.filter((entry) => entry.nutrition.length > 0).length;
console.log(`${output.length} ingredients, ${withDensity} with a density, ${withNutrition} linked to FDC → ${OUTPUT}`);
