// The starter catalogue's measure review (RP.2.2, PC-235): how a recipe measures each starter ingredient, which decides
// whether an amount of it is shown as a weight or a volume in the other measuring system.
//
//   node tools/catalog-starter/measures.mjs
//
// Reads the starter catalogue's keys and writes
// src/Services/Catalog/PantryCooks.Catalog.Domain/Managers/Starter/starter-measures.json, which Catalog loads once per
// VERSION onto every starter ingredient no editor has answered yet. Every key must be classified below — as one of the
// three answers or as deliberately unanswered — or the run stops.
//
// The answers, as the owner set them for RP.2.2:
//   weighed    flour, sugar, cocoa…: grams in metric, cups in US units
//   by-volume  butter, oats, nuts, rice…: millilitres in metric, cups in US units
//   poured     milk, oil, broth…: millilitres in metric, cups in US units
//   unanswered meat, fish, produce, cheese, bread, spices: millilitres in metric, and a weight stays a weight in US units
//              — so 500 g of chicken is never turned into cups.

import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const VERSION = 'measures-2026.12.1';
const CITATION =
  'PantryCooks starter measure review (2026-12): how US and metric recipes conventionally measure the ingredient.';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const starter = join(root, 'src/Services/Catalog/PantryCooks.Catalog.Domain/Managers/Starter');
const catalogue = JSON.parse(readFileSync(join(starter, 'starter-catalogue.json'), 'utf8'));

const words = (list) => list.trim().split(/\s+/);

const tables = {
  // Weighed in metric baking: flours and meals, starches, sugars, cocoa and chocolate, coconut, leaveners, gelatin.
  weighed: words(`all-purpose-flour bread-flour whole-wheat-flour cake-flour self-rising-flour almond-flour cornmeal
    cornstarch sugar brown-sugar powdered-sugar baking-powder baking-soda yeast cocoa-powder chocolate-chips dark-chocolate
    gelatin shredded-coconut`),

  // Solids a recipe measures by volume in both systems: butter and fats, oats, grains and rice, pulses, nuts, seeds,
  // dried fruit, crumbs, spoonable dairy and condiments, frozen vegetables.
  'by-volume': words(`butter unsalted-butter coconut-oil sour-cream plain-yogurt greek-yogurt ricotta cottage-cheese
    mascarpone rolled-oats steel-cut-oats white-rice brown-rice jasmine-rice basmati-rice arborio-rice quinoa couscous
    barley bulgur farro lentils red-lentils split-peas dried-black-beans almonds walnuts pecans cashews pistachios
    hazelnuts macadamia-nuts pine-nuts peanuts sesame-seeds sunflower-seeds pumpkin-seeds chia-seeds flaxseed raisins
    dried-cranberries dates dried-apricots breadcrumbs panko peanut-butter tahini mayonnaise ketchup yellow-mustard
    dijon-mustard jam salsa pesto tomato-paste pumpkin-puree refried-beans frozen-peas frozen-corn frozen-berries
    frozen-mixed-vegetables miso`),

  // Liquids, poured: milks and creams, syrups and honey, extracts, oils, vinegars, thin sauces, broths, wines, juices.
  poured: words(`milk skim-milk buttermilk heavy-cream half-and-half almond-milk soy-milk coconut-milk evaporated-milk
    sweetened-condensed-milk honey maple-syrup molasses corn-syrup vanilla-extract olive-oil vegetable-oil canola-oil
    sesame-oil peanut-oil white-vinegar apple-cider-vinegar red-wine-vinegar balsamic-vinegar rice-vinegar soy-sauce
    fish-sauce worcestershire-sauce hot-sauce sriracha barbecue-sauce hoisin-sauce oyster-sauce tomato-sauce
    marinara-sauce chicken-broth beef-broth vegetable-broth dry-white-wine dry-red-wine beer orange-juice apple-juice
    coffee water`),

  // Deliberately unanswered: weighed in metric and in US units alike, or counted, or measured in spoons.
  unanswered: words(`onion red-onion sweet-onion green-onion shallot leek garlic ginger carrot celery potato red-potato
    sweet-potato tomato cherry-tomato roma-tomato bell-pepper red-bell-pepper yellow-bell-pepper jalapeno serrano-pepper
    poblano-pepper zucchini yellow-squash butternut-squash acorn-squash spaghetti-squash pumpkin cucumber eggplant broccoli
    cauliflower cabbage red-cabbage napa-cabbage bok-choy brussels-sprouts kale spinach swiss-chard collard-greens arugula
    romaine-lettuce iceberg-lettuce butter-lettuce mixed-greens asparagus green-beans snow-peas corn mushroom
    cremini-mushroom portobello-mushroom shiitake-mushroom beet radish turnip parsnip fennel artichoke avocado okra
    bean-sprouts jicama apple banana lemon lime orange grapefruit strawberry blueberry raspberry blackberry cranberry grape
    peach nectarine plum pear cherry mango pineapple watermelon cantaloupe kiwi pomegranate apricot fig rhubarb plantain
    parsley cilantro basil mint dill rosemary thyme chives sage tarragon lemongrass
    chicken-breast chicken-thigh chicken-wing chicken-drumstick whole-chicken ground-chicken ground-turkey turkey-breast
    ground-beef beef-chuck beef-sirloin flank-steak ribeye-steak beef-stew-meat pork-chop pork-tenderloin pork-shoulder
    ground-pork bacon ham italian-sausage chorizo ground-lamb lamb-chop salmon cod tilapia halibut tuna-steak shrimp crab
    lobster scallop mussel clam
    egg egg-white egg-yolk cream-cheese cheddar mozzarella parmesan monterey-jack swiss-cheese provolone feta goat-cheese
    blue-cheese gruyere
    bread whole-wheat-bread baguette sourdough-bread flour-tortilla corn-tortilla pita hamburger-bun
    salt kosher-salt sea-salt black-pepper cumin paprika smoked-paprika chili-powder cayenne red-pepper-flakes
    ground-cinnamon cinnamon-stick ground-nutmeg ground-ginger ground-cloves allspice turmeric ground-coriander curry-powder
    garam-masala garlic-powder onion-powder dried-oregano dried-basil dried-thyme dried-rosemary dried-dill dried-parsley
    bay-leaf italian-seasoning cardamom fennel-seed mustard-seed star-anise saffron
    nonstick-spray
    diced-tomatoes crushed-tomatoes black-beans kidney-beans pinto-beans cannellini-beans chickpeas canned-tuna anchovies
    green-chiles capers kalamata-olives black-olives pickles roasted-red-peppers
    spaghetti penne elbow-macaroni fettuccine linguine lasagna-noodles egg-noodles rice-noodles
    frozen-spinach puff-pastry pie-crust vanilla-ice-cream
    tofu tempeh ice`),
};

const answer = new Map();
for (const [measure, keys] of Object.entries(tables)) {
  for (const key of keys) {
    if (answer.has(key)) throw new Error(`${key} is classified twice (${answer.get(key)} and ${measure}).`);
    answer.set(key, measure);
  }
}

const keys = catalogue.ingredients.map((ingredient) => ingredient.key);
const missing = keys.filter((key) => !answer.has(key));
const unknown = [...answer.keys()].filter((key) => !keys.includes(key));
if (missing.length > 0) throw new Error(`Not classified: ${missing.join(', ')}.`);
if (unknown.length > 0) throw new Error(`Not in the starter catalogue: ${unknown.join(', ')}.`);

const review = {
  version: VERSION,
  citation: CITATION,
  ingredients: keys
    .filter((key) => answer.get(key) !== 'unanswered')
    .map((key) => ({ key, measure: answer.get(key) })),
};

writeFileSync(join(starter, 'starter-measures.json'), JSON.stringify(review, null, 2) + '\n');
const counts = Object.fromEntries(Object.keys(tables).map((measure) => [measure, tables[measure].length]));
console.log(`Wrote starter-measures.json: ${JSON.stringify(counts)}.`);
