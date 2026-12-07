// The starter catalogue's diet review (RP.1.9): whether each starter ingredient is vegetarian, vegan and gluten-free.
//
//   node tools/catalog-starter/diets.mjs
//
// Reads the starter catalogue (its keys and allergen answers) and writes
// src/Services/Catalog/PantryCooks.Catalog.Domain/Managers/Starter/starter-diets.json, which Catalog loads once per
// VERSION onto every starter ingredient no editor has answered yet. Every key must be classified below, or the run
// stops: nothing is answered by default.
//
// The review is conservative. An answer is given only where the food itself settles it; where a brand, a process or a
// tradition decides — rennet in a hard cheese, bone char in white sugar, fining in wine and beer, oats grown beside
// wheat, a sauce whose recipe varies — the diet is left unanswered, which Recipes reads as not confirmed and never as
// suitable. Each answer is the review's, cites it, and says that cross-contact is not assessed.
//
// And it never says less than the allergens do: an ingredient made from milk or eggs is not vegan, one made from fish or
// shellfish is not vegetarian, and one made from wheat is not gluten-free, whatever the tables below say. Catalog
// refuses an answer that contradicts its allergens, so this is checked here too.

import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const VERSION = 'diets-2026.12.1';
const CITATION =
  'PantryCooks starter diet review (2026-12): judged from what the food is made from. Cross-contact and processing aids are not assessed.';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const starter = join(root, 'src/Services/Catalog/PantryCooks.Catalog.Domain/Managers/Starter');
const catalogue = JSON.parse(readFileSync(join(starter, 'starter-catalogue.json'), 'utf8'));

// Answers: 'S' suitable, 'N' not suitable, '-' not answered (not confirmed). Columns: vegetarian, vegan, gluten-free.
const tables = [
  // Plants as they grow, their oils and plain vinegars, water and ice: suitable for all three.
  ['SSS', `onion red-onion sweet-onion green-onion shallot leek garlic ginger carrot celery potato red-potato sweet-potato
    tomato cherry-tomato roma-tomato bell-pepper red-bell-pepper yellow-bell-pepper jalapeno serrano-pepper poblano-pepper
    zucchini yellow-squash butternut-squash acorn-squash spaghetti-squash pumpkin cucumber eggplant broccoli cauliflower
    cabbage red-cabbage napa-cabbage bok-choy brussels-sprouts kale spinach swiss-chard collard-greens arugula
    romaine-lettuce iceberg-lettuce butter-lettuce mixed-greens asparagus green-beans snow-peas corn mushroom
    cremini-mushroom portobello-mushroom shiitake-mushroom beet radish turnip parsnip fennel artichoke avocado okra
    bean-sprouts jicama apple banana lemon lime orange grapefruit strawberry blueberry raspberry blackberry cranberry grape
    peach nectarine plum pear cherry mango pineapple watermelon cantaloupe kiwi pomegranate apricot fig rhubarb plantain
    parsley cilantro basil mint dill rosemary thyme chives sage tarragon lemongrass
    olive-oil vegetable-oil canola-oil coconut-oil sesame-oil peanut-oil
    white-vinegar apple-cider-vinegar rice-vinegar
    salt kosher-salt sea-salt black-pepper cumin paprika smoked-paprika cayenne red-pepper-flakes ground-cinnamon
    cinnamon-stick ground-nutmeg ground-ginger ground-cloves allspice turmeric ground-coriander garlic-powder onion-powder
    dried-oregano dried-basil dried-thyme dried-rosemary dried-dill dried-parsley bay-leaf cardamom fennel-seed mustard-seed
    star-anise saffron
    cornstarch almond-flour maple-syrup molasses corn-syrup baking-soda yeast vanilla-extract cocoa-powder shredded-coconut
    white-rice brown-rice jasmine-rice basmati-rice arborio-rice quinoa lentils red-lentils split-peas dried-black-beans
    
    almonds walnuts pecans cashews pistachios hazelnuts macadamia-nuts pine-nuts peanuts sesame-seeds sunflower-seeds
    pumpkin-seeds chia-seeds flaxseed raisins dates dried-apricots
    frozen-peas frozen-corn frozen-spinach frozen-mixed-vegetables frozen-berries
    diced-tomatoes crushed-tomatoes tomato-paste coconut-milk black-beans kidney-beans pinto-beans cannellini-beans
    chickpeas green-chiles capers kalamata-olives black-olives pickles roasted-red-peppers pumpkin-puree
    orange-juice apple-juice coffee almond-milk tofu tahini water ice`],

  // Wheat, barley and the foods made from them: vegetarian and vegan as plants, never gluten-free. The allergen rule
  // below also catches every wheat food; barley is here because it is not one of the nine.
  ['SSN', `all-purpose-flour bread-flour whole-wheat-flour cake-flour self-rising-flour barley bulgur farro couscous
    spaghetti penne elbow-macaroni linguine`],

  // Plants whose gluten depends on a mill or a blend: grown or packed beside wheat, or a mix whose fillers vary.
  ['SS-', `rolled-oats steel-cut-oats cornmeal baking-powder chili-powder curry-powder garam-masala italian-seasoning
    corn-tortilla tomato-sauce soy-sauce sriracha salsa yellow-mustard tempeh miso rice-noodles soy-milk`],

  // Sweetened with white sugar, which may be filtered through bone char: vegetarian, vegan not confirmed.
  ['S-S', `sugar brown-sugar powdered-sugar jam dried-cranberries`],

  // Wine vinegars and dijon: fining agents decide veganism; vegetarian and gluten-free by what they are.
  ['S-S', `red-wine-vinegar balsamic-vinegar`],
  ['S--', `dijon-mustard ketchup peanut-butter hoisin-sauce`],

  // Honey: from bees.
  ['SNS', `honey`],

  // Milk and eggs and what is made from them alone: vegetarian, not vegan (the allergen rule also says so).
  ['SNS', `egg egg-white egg-yolk milk skim-milk buttermilk heavy-cream half-and-half butter unsalted-butter
    plain-yogurt greek-yogurt evaporated-milk sweetened-condensed-milk ricotta mascarpone`],
  ['SN-', `sour-cream cream-cheese vanilla-ice-cream mayonnaise`],

  // Hard cheeses: rennet may be animal, so vegetarian is not confirmed. Parmesan is made with calf rennet by its own
  // rules. Natural cheese has no gluten; blue cheese's moulds are sometimes grown on bread.
  ['-NS', `cheddar mozzarella monterey-jack swiss-cheese provolone feta goat-cheese gruyere cottage-cheese`],
  ['NNS', `parmesan`],
  ['-N-', `blue-cheese`],

  // Meat, poultry, fish and shellfish as they come, and gelatin, which is made from animals.
  ['NNS', `chicken-breast chicken-thigh chicken-wing chicken-drumstick whole-chicken ground-chicken ground-turkey
    turkey-breast ground-beef beef-chuck beef-sirloin flank-steak ribeye-steak beef-stew-meat pork-chop pork-tenderloin
    pork-shoulder ground-pork ground-lamb lamb-chop salmon cod tilapia halibut tuna-steak shrimp crab lobster scallop mussel
    clam gelatin`],

  // Cured, packed or brewed from animals: gluten depends on the maker.
  ['NN-', `bacon ham italian-sausage chorizo canned-tuna anchovies chicken-broth beef-broth fish-sauce oyster-sauce
    worcestershire-sauce`],

  // Pesto: Parmesan, so not vegetarian by tradition — but a shop's may use another cheese.
  ['-N-', `pesto`],

  // Doughs and breads: may carry milk, eggs, lard or honey, so neither vegetarian nor vegan is confirmed; made from
  // wheat, never gluten-free.
  ['--N', `bread whole-wheat-bread baguette sourdough-bread flour-tortilla pita hamburger-bun breadcrumbs panko
    puff-pastry pie-crust fettuccine lasagna-noodles egg-noodles`],

  // Brand and process decide everything: fining in wine and beer, lard in refried beans, milk in chocolate, spray
  // flavourings, sauces whose recipes vary.
  ['---', `dry-white-wine dry-red-wine refried-beans chocolate-chips dark-chocolate nonstick-spray hot-sauce
    barbecue-sauce marinara-sauce vegetable-broth`],

  // Beer is brewed from barley: never gluten-free; fining decides the rest.
  ['--N', `beer`],
];

const diets = ['vegetarian', 'vegan', 'gluten-free'];
const answers = new Map();
for (const [code, keys] of tables) {
  for (const key of keys.split(/\s+/).filter(Boolean)) {
    if (answers.has(key)) {
      throw new Error(`${key} is classified twice.`);
    }

    answers.set(key, code);
  }
}

const entries = [];
for (const ingredient of catalogue.ingredients) {
  const code = answers.get(ingredient.key);
  if (code === undefined) {
    throw new Error(`${ingredient.key} is not classified: put it in a table, or in '---' to leave it unanswered.`);
  }

  answers.delete(ingredient.key);
  const contains = new Set((ingredient.allergens ?? []).filter((flag) => flag.status === 'contains').map((flag) => flag.key));
  const answer = Object.fromEntries(diets.map((diet, index) => [diet, { S: 'suitable', N: 'not-suitable', '-': null }[code[index]]]));

  // Never less than the allergens say.
  if (['milk', 'eggs', 'fish', 'crustacean-shellfish'].some((allergen) => contains.has(allergen))) answer.vegan = 'not-suitable';
  if (['fish', 'crustacean-shellfish'].some((allergen) => contains.has(allergen))) answer.vegetarian = 'not-suitable';
  if (contains.has('wheat')) answer['gluten-free'] = 'not-suitable';
  if (answer.vegetarian === 'not-suitable') answer.vegan = 'not-suitable';

  const given = diets.filter((diet) => answer[diet] !== null).map((diet) => ({ diet, status: answer[diet] }));
  if (given.length > 0) {
    entries.push({ key: ingredient.key, diets: given });
  }
}

if (answers.size > 0) {
  throw new Error(`Classified but not in the starter catalogue: ${[...answers.keys()].join(', ')}.`);
}

const output = { version: VERSION, source: 'editor-review', citation: CITATION, ingredients: entries };
writeFileSync(join(starter, 'starter-diets.json'), `${JSON.stringify(output, null, 2)}\n`);
console.log(`Wrote ${entries.length} ingredients' diet answers (${VERSION}).`);
