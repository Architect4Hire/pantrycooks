// The PantryCooks starter catalogue, written for PantryCooks (RP.0.9, AD-03): the ingredients a US home kitchen
// reaches for most, each with its name and plural, the synonyms people type, its default aisle, the USDA FoodData
// Central SR Legacy food its density and nutrition link are read from, and its allergen review.
//
// This list is PantryCooks' own work. The densities and the FDC ids are not typed here: generate.mjs reads them from
// the USDA dataset (public domain, CC0 1.0) by the exact SR Legacy description below, so a wrong description fails
// the generator rather than shipping a guessed number. See README.md.
//
// Each entry: i(key, singular, plural, aisle, fdcDescription, review, contains, synonyms)
//   plural          null for a mass noun ("flour"), which has no plural worth storing
//   fdcDescription  the SR Legacy food's exact description, or null when no SR Legacy food is the same thing
//   review          W — a single-ingredient whole food reviewed against the nine major food allergens: every one it
//                       is not listed as containing is recorded "does not contain", citing the review
//                   P — partly reviewed: only what it certainly contains is recorded; the rest stays not confirmed
//                       (a packaged or mixed food whose recipe varies by brand, or one this review was not sure of)
//   contains        major food allergens (FD&C Act §201(qq)) it is, or is made from
//   synonyms        "singular|plural" or "singular" — each must be unique across the whole catalogue

export const W = 'whole-food';
export const P = 'partial';

const ingredients = [];

function i(key, singular, plural, aisle, fdcDescription, review, contains, synonyms = []) {
  ingredients.push({ key, singular, plural, aisle, fdcDescription, review, contains, synonyms });
}

// ---------------------------------------------------------------- Produce: vegetables
i('onion', 'onion', 'onions', 'produce', 'Onions, raw', W, [], ['yellow onion|yellow onions', 'brown onion|brown onions']);
i('red-onion', 'red onion', 'red onions', 'produce', 'Onions, raw', W, [], ['purple onion|purple onions']);
i('sweet-onion', 'sweet onion', 'sweet onions', 'produce', 'Onions, sweet, raw', W, [], ['vidalia onion|vidalia onions']);
i('green-onion', 'green onion', 'green onions', 'produce', 'Onions, spring or scallions (includes tops and bulb), raw', W, [], ['scallion|scallions', 'spring onion|spring onions']);
i('shallot', 'shallot', 'shallots', 'produce', 'Shallots, raw', W, []);
i('leek', 'leek', 'leeks', 'produce', 'Leeks, (bulb and lower leaf-portion), raw', W, []);
i('garlic', 'garlic', null, 'produce', 'Garlic, raw', W, [], ['garlic clove|garlic cloves']);
i('ginger', 'ginger', null, 'produce', 'Ginger root, raw', W, [], ['fresh ginger', 'ginger root']);
i('carrot', 'carrot', 'carrots', 'produce', 'Carrots, raw', W, []);
i('celery', 'celery', null, 'produce', 'Celery, raw', W, [], ['celery stalk|celery stalks', 'celery rib|celery ribs']);
i('potato', 'potato', 'potatoes', 'produce', 'Potatoes, flesh and skin, raw', W, [], ['russet potato|russet potatoes']);
i('red-potato', 'red potato', 'red potatoes', 'produce', 'Potatoes, red, flesh and skin, raw', W, []);
i('sweet-potato', 'sweet potato', 'sweet potatoes', 'produce', 'Sweet potato, raw, unprepared (Includes foods for USDA\'s Food Distribution Program)', W, [], ['yam|yams']);
i('tomato', 'tomato', 'tomatoes', 'produce', 'Tomatoes, red, ripe, raw, year round average', W, []);
i('cherry-tomato', 'cherry tomato', 'cherry tomatoes', 'produce', 'Tomatoes, red, ripe, raw, year round average', W, [], ['grape tomato|grape tomatoes']);
i('roma-tomato', 'roma tomato', 'roma tomatoes', 'produce', 'Tomatoes, red, ripe, raw, year round average', W, [], ['plum tomato|plum tomatoes']);
i('bell-pepper', 'bell pepper', 'bell peppers', 'produce', 'Peppers, sweet, green, raw', W, [], ['green bell pepper|green bell peppers', 'green pepper|green peppers', 'capsicum|capsicums']);
i('red-bell-pepper', 'red bell pepper', 'red bell peppers', 'produce', 'Peppers, sweet, red, raw', W, [], ['red pepper|red peppers']);
i('yellow-bell-pepper', 'yellow bell pepper', 'yellow bell peppers', 'produce', 'Peppers, sweet, yellow, raw', W, [], ['yellow pepper|yellow peppers']);
i('jalapeno', 'jalapeño', 'jalapeños', 'produce', 'Peppers, jalapeno, raw', W, [], ['jalapeño pepper|jalapeño peppers']);
i('serrano-pepper', 'serrano pepper', 'serrano peppers', 'produce', 'Peppers, serrano, raw', W, [], ['serrano|serranos']);
i('poblano-pepper', 'poblano pepper', 'poblano peppers', 'produce', null, W, [], ['poblano|poblanos']);
i('zucchini', 'zucchini', 'zucchini', 'produce', 'Squash, summer, zucchini, includes skin, raw', W, [], ['courgette|courgettes']);
i('yellow-squash', 'yellow squash', 'yellow squash', 'produce', 'Squash, summer, crookneck and straightneck, raw', W, [], ['summer squash']);
i('butternut-squash', 'butternut squash', 'butternut squash', 'produce', 'Squash, winter, butternut, raw', W, []);
i('acorn-squash', 'acorn squash', 'acorn squash', 'produce', 'Squash, winter, acorn, raw', W, []);
i('spaghetti-squash', 'spaghetti squash', 'spaghetti squash', 'produce', 'Squash, winter, spaghetti, raw', W, []);
i('pumpkin', 'pumpkin', 'pumpkins', 'produce', 'Pumpkin, raw', W, []);
i('cucumber', 'cucumber', 'cucumbers', 'produce', 'Cucumber, with peel, raw', W, []);
i('eggplant', 'eggplant', 'eggplants', 'produce', 'Eggplant, raw', W, [], ['aubergine|aubergines']);
i('broccoli', 'broccoli', null, 'produce', 'Broccoli, raw', W, [], ['broccoli floret|broccoli florets']);
i('cauliflower', 'cauliflower', null, 'produce', 'Cauliflower, raw', W, [], ['cauliflower floret|cauliflower florets']);
i('cabbage', 'cabbage', 'cabbages', 'produce', 'Cabbage, raw', W, [], ['green cabbage']);
i('red-cabbage', 'red cabbage', null, 'produce', 'Cabbage, red, raw', W, [], ['purple cabbage']);
i('napa-cabbage', 'napa cabbage', null, 'produce', 'Cabbage, chinese (pe-tsai), raw', W, [], ['chinese cabbage']);
i('bok-choy', 'bok choy', null, 'produce', 'Cabbage, chinese (pak-choi), raw', W, [], ['pak choi', 'pak choy']);
i('brussels-sprouts', 'brussels sprout', 'brussels sprouts', 'produce', 'Brussels sprouts, raw', W, []);
i('kale', 'kale', null, 'produce', 'Kale, raw', W, [], ['lacinato kale', 'tuscan kale']);
i('spinach', 'spinach', null, 'produce', 'Spinach, raw', W, [], ['baby spinach']);
i('swiss-chard', 'swiss chard', null, 'produce', 'Chard, swiss, raw', W, [], ['chard', 'rainbow chard']);
i('collard-greens', 'collard greens', 'collard greens', 'produce', 'Collards, raw', W, [], ['collards']);
i('arugula', 'arugula', null, 'produce', 'Arugula, raw', W, [], ['rocket']);
i('romaine-lettuce', 'romaine lettuce', null, 'produce', 'Lettuce, cos or romaine, raw', W, [], ['romaine', 'cos lettuce']);
i('iceberg-lettuce', 'iceberg lettuce', null, 'produce', 'Lettuce, iceberg (includes crisphead types), raw', W, [], ['iceberg']);
i('butter-lettuce', 'butter lettuce', null, 'produce', 'Lettuce, butterhead (includes boston and bibb types), raw', W, [], ['bibb lettuce', 'boston lettuce']);
i('mixed-greens', 'mixed greens', 'mixed greens', 'produce', null, W, [], ['spring mix', 'mesclun']);
i('asparagus', 'asparagus', null, 'produce', 'Asparagus, raw', W, [], ['asparagus spear|asparagus spears']);
i('green-beans', 'green bean', 'green beans', 'produce', 'Beans, snap, green, raw', W, [], ['string bean|string beans', 'snap bean|snap beans', 'haricot vert|haricots verts']);
i('snow-peas', 'snow pea', 'snow peas', 'produce', 'Peas, edible-podded, raw', W, [], ['sugar snap pea|sugar snap peas', 'snap pea|snap peas']);
i('corn', 'corn', null, 'produce', 'Corn, sweet, yellow, raw', W, [], ['sweet corn', 'corn kernel|corn kernels', 'corn on the cob']);
i('mushroom', 'mushroom', 'mushrooms', 'produce', 'Mushrooms, white, raw', W, [], ['white mushroom|white mushrooms', 'button mushroom|button mushrooms']);
i('cremini-mushroom', 'cremini mushroom', 'cremini mushrooms', 'produce', 'Mushrooms, brown, italian, or crimini, raw', W, [], ['baby bella mushroom|baby bella mushrooms', 'crimini mushroom|crimini mushrooms']);
i('portobello-mushroom', 'portobello mushroom', 'portobello mushrooms', 'produce', 'Mushrooms, portabella, raw', W, [], ['portabella mushroom|portabella mushrooms']);
i('shiitake-mushroom', 'shiitake mushroom', 'shiitake mushrooms', 'produce', 'Mushrooms, shiitake, raw', W, [], ['shiitake|shiitakes']);
i('beet', 'beet', 'beets', 'produce', 'Beets, raw', W, [], ['beetroot|beetroots']);
i('radish', 'radish', 'radishes', 'produce', 'Radishes, raw', W, []);
i('turnip', 'turnip', 'turnips', 'produce', 'Turnips, raw', W, []);
i('parsnip', 'parsnip', 'parsnips', 'produce', 'Parsnips, raw', W, []);
i('fennel', 'fennel bulb', 'fennel bulbs', 'produce', 'Fennel, bulb, raw', W, [], ['fennel']);
i('artichoke', 'artichoke', 'artichokes', 'produce', 'Artichokes, (globe or french), raw', W, []);
i('avocado', 'avocado', 'avocados', 'produce', 'Avocados, raw, all commercial varieties', W, []);
i('okra', 'okra', null, 'produce', 'Okra, raw', W, []);
i('bean-sprouts', 'bean sprout', 'bean sprouts', 'produce', 'Mung beans, mature seeds, sprouted, raw', W, [], ['mung bean sprout|mung bean sprouts']);
i('jicama', 'jicama', 'jicamas', 'produce', 'Yambean (jicama), raw', W, []);

// ---------------------------------------------------------------- Produce: fruit
i('apple', 'apple', 'apples', 'produce', 'Apples, raw, with skin (Includes foods for USDA\'s Food Distribution Program)', W, []);
i('banana', 'banana', 'bananas', 'produce', 'Bananas, raw', W, []);
i('lemon', 'lemon', 'lemons', 'produce', 'Lemons, raw, without peel', W, []);
i('lime', 'lime', 'limes', 'produce', 'Limes, raw', W, []);
i('orange', 'orange', 'oranges', 'produce', 'Oranges, raw, all commercial varieties', W, []);
i('grapefruit', 'grapefruit', 'grapefruits', 'produce', 'Grapefruit, raw, pink and red, all areas', W, []);
i('strawberry', 'strawberry', 'strawberries', 'produce', 'Strawberries, raw', W, []);
i('blueberry', 'blueberry', 'blueberries', 'produce', 'Blueberries, raw', W, []);
i('raspberry', 'raspberry', 'raspberries', 'produce', 'Raspberries, raw', W, []);
i('blackberry', 'blackberry', 'blackberries', 'produce', 'Blackberries, raw', W, []);
i('cranberry', 'cranberry', 'cranberries', 'produce', 'Cranberries, raw', W, []);
i('grape', 'grape', 'grapes', 'produce', 'Grapes, red or green (European type, such as Thompson seedless), raw', W, []);
i('peach', 'peach', 'peaches', 'produce', 'Peaches, yellow, raw', W, []);
i('nectarine', 'nectarine', 'nectarines', 'produce', 'Nectarines, raw', W, []);
i('plum', 'plum', 'plums', 'produce', 'Plums, raw', W, []);
i('pear', 'pear', 'pears', 'produce', 'Pears, raw', W, []);
i('cherry', 'cherry', 'cherries', 'produce', 'Cherries, sweet, raw', W, []);
i('mango', 'mango', 'mangoes', 'produce', 'Mangos, raw', W, []);
i('pineapple', 'pineapple', 'pineapples', 'produce', 'Pineapple, raw, all varieties', W, []);
i('watermelon', 'watermelon', 'watermelons', 'produce', 'Watermelon, raw', W, []);
i('cantaloupe', 'cantaloupe', 'cantaloupes', 'produce', 'Melons, cantaloupe, raw', W, [], ['muskmelon|muskmelons']);
i('kiwi', 'kiwi', 'kiwis', 'produce', 'Kiwifruit, green, raw', W, [], ['kiwifruit|kiwifruits']);
i('pomegranate', 'pomegranate', 'pomegranates', 'produce', 'Pomegranates, raw', W, []);
i('apricot', 'apricot', 'apricots', 'produce', 'Apricots, raw', W, []);
i('fig', 'fig', 'figs', 'produce', 'Figs, raw', W, []);
i('rhubarb', 'rhubarb', null, 'produce', 'Rhubarb, raw', W, []);
i('plantain', 'plantain', 'plantains', 'produce', 'Plantains, yellow, raw', W, []);

// ---------------------------------------------------------------- Produce: fresh herbs
i('parsley', 'parsley', null, 'produce', 'Parsley, fresh', W, [], ['flat-leaf parsley', 'italian parsley', 'curly parsley']);
i('cilantro', 'cilantro', null, 'produce', 'Coriander (cilantro) leaves, raw', W, [], ['coriander leaves', 'fresh coriander']);
i('basil', 'basil', null, 'produce', 'Basil, fresh', W, [], ['fresh basil', 'sweet basil']);
i('mint', 'mint', null, 'produce', 'Spearmint, fresh', W, [], ['fresh mint', 'spearmint']);
i('dill', 'dill', null, 'produce', 'Dill weed, fresh', W, [], ['fresh dill', 'dill weed']);
i('rosemary', 'rosemary', null, 'produce', 'Rosemary, fresh', W, [], ['fresh rosemary']);
i('thyme', 'thyme', null, 'produce', 'Thyme, fresh', W, [], ['fresh thyme']);
i('chives', 'chives', 'chives', 'produce', 'Chives, raw', W, [], ['chive']);
i('sage', 'sage', null, 'produce', null, W, [], ['fresh sage']);
i('tarragon', 'tarragon', null, 'produce', null, W, [], ['fresh tarragon']);
i('lemongrass', 'lemongrass', null, 'produce', 'Lemon grass (citronella), raw', W, [], ['lemon grass']);

// ---------------------------------------------------------------- Meat and seafood
i('chicken-breast', 'chicken breast', 'chicken breasts', 'meat-seafood', 'Chicken, broiler or fryers, breast, skinless, boneless, meat only, raw', W, [], ['boneless skinless chicken breast|boneless skinless chicken breasts']);
i('chicken-thigh', 'chicken thigh', 'chicken thighs', 'meat-seafood', 'Chicken, broilers or fryers, dark meat, thigh, meat only, raw', W, []);
i('chicken-wing', 'chicken wing', 'chicken wings', 'meat-seafood', 'Chicken, broilers or fryers, wing, meat and skin, raw', W, []);
i('chicken-drumstick', 'chicken drumstick', 'chicken drumsticks', 'meat-seafood', 'Chicken, broilers or fryers, drumstick, meat and skin, raw', W, []);
i('whole-chicken', 'whole chicken', 'whole chickens', 'meat-seafood', 'Chicken, broilers or fryers, meat and skin, raw', W, [], ['roasting chicken|roasting chickens']);
i('ground-chicken', 'ground chicken', null, 'meat-seafood', 'Chicken, ground, raw', W, []);
i('ground-turkey', 'ground turkey', null, 'meat-seafood', 'Turkey, Ground, raw', W, []);
i('turkey-breast', 'turkey breast', 'turkey breasts', 'meat-seafood', 'Turkey, whole, breast, meat only, raw', W, []);
i('ground-beef', 'ground beef', null, 'meat-seafood', 'Beef, ground, 80% lean meat / 20% fat, raw', W, [], ['hamburger meat', 'minced beef', 'beef mince']);
i('beef-chuck', 'beef chuck roast', 'beef chuck roasts', 'meat-seafood', null, W, [], ['chuck roast|chuck roasts']);
i('beef-sirloin', 'sirloin steak', 'sirloin steaks', 'meat-seafood', null, W, [], ['beef sirloin']);
i('flank-steak', 'flank steak', 'flank steaks', 'meat-seafood', null, W, []);
i('ribeye-steak', 'ribeye steak', 'ribeye steaks', 'meat-seafood', null, W, [], ['rib eye steak|rib eye steaks']);
i('beef-stew-meat', 'beef stew meat', null, 'meat-seafood', null, W, [], ['stewing beef']);
i('pork-chop', 'pork chop', 'pork chops', 'meat-seafood', null, W, []);
i('pork-tenderloin', 'pork tenderloin', 'pork tenderloins', 'meat-seafood', 'Pork, fresh, loin, tenderloin, separable lean only, raw', W, []);
i('pork-shoulder', 'pork shoulder', 'pork shoulders', 'meat-seafood', null, W, [], ['pork butt|pork butts', 'boston butt|boston butts']);
i('ground-pork', 'ground pork', null, 'meat-seafood', 'Pork, fresh, ground, raw', W, [], ['pork mince']);
i('bacon', 'bacon', null, 'meat-seafood', null, P, [], ['bacon strip|bacon strips', 'bacon slice|bacon slices']);
i('ham', 'ham', null, 'meat-seafood', null, P, []);
i('italian-sausage', 'italian sausage', 'italian sausages', 'meat-seafood', null, P, []);
i('chorizo', 'chorizo', null, 'meat-seafood', null, P, []);
i('ground-lamb', 'ground lamb', null, 'meat-seafood', 'Lamb, ground, raw', W, []);
i('lamb-chop', 'lamb chop', 'lamb chops', 'meat-seafood', null, W, []);
i('salmon', 'salmon fillet', 'salmon fillets', 'meat-seafood', 'Fish, salmon, Atlantic, farmed, raw', W, ['fish'], ['salmon']);
i('cod', 'cod fillet', 'cod fillets', 'meat-seafood', 'Fish, cod, Atlantic, raw', W, ['fish'], ['cod']);
i('tilapia', 'tilapia fillet', 'tilapia fillets', 'meat-seafood', 'Fish, tilapia, raw', W, ['fish'], ['tilapia']);
i('halibut', 'halibut fillet', 'halibut fillets', 'meat-seafood', 'Fish, halibut, Atlantic and Pacific, raw', W, ['fish'], ['halibut']);
i('tuna-steak', 'tuna steak', 'tuna steaks', 'meat-seafood', 'Fish, tuna, fresh, yellowfin, raw', W, ['fish'], ['ahi tuna', 'fresh tuna']);
i('shrimp', 'shrimp', 'shrimp', 'meat-seafood', 'Crustaceans, shrimp, raw', W, ['crustacean-shellfish'], ['prawn|prawns']);
i('crab', 'crabmeat', null, 'meat-seafood', null, W, ['crustacean-shellfish'], ['crab meat', 'lump crab meat']);
i('lobster', 'lobster tail', 'lobster tails', 'meat-seafood', 'Crustaceans, lobster, northern, raw', W, ['crustacean-shellfish'], ['lobster']);
i('scallop', 'scallop', 'scallops', 'meat-seafood', null, P, [], ['sea scallop|sea scallops']);
i('mussel', 'mussel', 'mussels', 'meat-seafood', null, P, []);
i('clam', 'clam', 'clams', 'meat-seafood', null, P, []);

// ---------------------------------------------------------------- Dairy and eggs
i('egg', 'egg', 'eggs', 'dairy-eggs', 'Egg, whole, raw, fresh', W, ['eggs'], ['large egg|large eggs', 'whole egg|whole eggs']);
i('egg-white', 'egg white', 'egg whites', 'dairy-eggs', 'Egg, white, raw, fresh', W, ['eggs']);
i('egg-yolk', 'egg yolk', 'egg yolks', 'dairy-eggs', 'Egg, yolk, raw, fresh', W, ['eggs']);
i('milk', 'milk', null, 'dairy-eggs', 'Milk, whole, 3.25% milkfat, with added vitamin D', W, ['milk'], ['whole milk']);
i('skim-milk', 'skim milk', null, 'dairy-eggs', 'Milk, nonfat, fluid, with added vitamin A and vitamin D (fat free or skim)', W, ['milk'], ['nonfat milk', 'fat-free milk']);
i('buttermilk', 'buttermilk', null, 'dairy-eggs', 'Milk, buttermilk, fluid, cultured, lowfat', P, ['milk']);
i('heavy-cream', 'heavy cream', null, 'dairy-eggs', 'Cream, fluid, heavy whipping', W, ['milk'], ['heavy whipping cream', 'whipping cream']);
i('half-and-half', 'half-and-half', null, 'dairy-eggs', 'Cream, fluid, half and half', W, ['milk'], ['half and half']);
i('butter', 'butter', null, 'dairy-eggs', 'Butter, salted', W, ['milk'], ['salted butter']);
i('unsalted-butter', 'unsalted butter', null, 'dairy-eggs', 'Butter, without salt', W, ['milk'], ['sweet butter']);
i('sour-cream', 'sour cream', null, 'dairy-eggs', 'Cream, sour, cultured', P, ['milk']);
i('cream-cheese', 'cream cheese', null, 'dairy-eggs', 'Cheese, cream', P, ['milk']);
i('plain-yogurt', 'plain yogurt', null, 'dairy-eggs', 'Yogurt, plain, whole milk', P, ['milk'], ['yogurt', 'yoghurt']);
i('greek-yogurt', 'greek yogurt', null, 'dairy-eggs', 'Yogurt, Greek, plain, whole milk', P, ['milk'], ['greek yoghurt']);
i('cheddar', 'cheddar cheese', null, 'dairy-eggs', 'Cheese, cheddar (Includes foods for USDA\'s Food Distribution Program)', P, ['milk'], ['cheddar', 'sharp cheddar']);
i('mozzarella', 'mozzarella cheese', null, 'dairy-eggs', 'Cheese, mozzarella, whole milk', P, ['milk'], ['mozzarella', 'fresh mozzarella']);
i('parmesan', 'parmesan cheese', null, 'dairy-eggs', 'Cheese, parmesan, grated', P, ['milk'], ['parmesan', 'parmigiano-reggiano', 'parmigiano reggiano']);
i('monterey-jack', 'monterey jack cheese', null, 'dairy-eggs', 'Cheese, monterey', P, ['milk'], ['monterey jack', 'jack cheese']);
i('swiss-cheese', 'swiss cheese', null, 'dairy-eggs', 'Cheese, swiss', P, ['milk']);
i('provolone', 'provolone cheese', null, 'dairy-eggs', 'Cheese, provolone', P, ['milk'], ['provolone']);
i('feta', 'feta cheese', null, 'dairy-eggs', 'Cheese, feta', P, ['milk'], ['feta']);
i('goat-cheese', 'goat cheese', null, 'dairy-eggs', 'Cheese, goat, soft type', P, ['milk'], ['chevre', 'chèvre']);
i('ricotta', 'ricotta cheese', null, 'dairy-eggs', 'Cheese, ricotta, whole milk', P, ['milk'], ['ricotta']);
i('cottage-cheese', 'cottage cheese', null, 'dairy-eggs', 'Cheese, cottage, creamed, large or small curd', P, ['milk']);
i('blue-cheese', 'blue cheese', null, 'dairy-eggs', 'Cheese, blue', P, ['milk'], ['bleu cheese', 'gorgonzola']);
i('gruyere', 'gruyère cheese', null, 'dairy-eggs', 'Cheese, gruyere', P, ['milk'], ['gruyère', 'gruyere']);
i('mascarpone', 'mascarpone', null, 'dairy-eggs', null, P, ['milk'], ['mascarpone cheese']);

// ---------------------------------------------------------------- Bakery
i('bread', 'bread', null, 'bakery', 'Bread, white, commercially prepared (includes soft bread crumbs)', P, ['wheat'], ['white bread', 'sandwich bread']);
i('whole-wheat-bread', 'whole wheat bread', null, 'bakery', 'Bread, whole-wheat, commercially prepared', P, ['wheat'], ['wholemeal bread']);
i('baguette', 'baguette', 'baguettes', 'bakery', null, P, ['wheat'], ['french bread']);
i('sourdough-bread', 'sourdough bread', null, 'bakery', null, P, ['wheat'], ['sourdough']);
i('flour-tortilla', 'flour tortilla', 'flour tortillas', 'bakery', 'Tortillas, ready-to-bake or -fry, flour, refrigerated', P, ['wheat']);
i('corn-tortilla', 'corn tortilla', 'corn tortillas', 'bakery', 'Tortillas, ready-to-bake or -fry, corn', P, []);
i('pita', 'pita bread', 'pita breads', 'bakery', 'Bread, pita, white, enriched', P, ['wheat'], ['pita|pitas']);
i('hamburger-bun', 'hamburger bun', 'hamburger buns', 'bakery', null, P, ['wheat'], ['burger bun|burger buns']);
i('breadcrumbs', 'breadcrumbs', null, 'bakery', 'Bread, crumbs, dry, grated, plain', P, ['wheat'], ['bread crumbs', 'dry breadcrumbs']);
i('panko', 'panko', null, 'bakery', null, P, ['wheat'], ['panko breadcrumbs', 'japanese breadcrumbs']);

// ---------------------------------------------------------------- Baking
i('all-purpose-flour', 'all-purpose flour', null, 'baking', 'Wheat flour, white, all-purpose, enriched, bleached', W, ['wheat'], ['flour', 'plain flour', 'ap flour']);
i('bread-flour', 'bread flour', null, 'baking', 'Wheat flour, white, bread, enriched', W, ['wheat'], ['strong flour']);
i('whole-wheat-flour', 'whole wheat flour', null, 'baking', 'Wheat flour, whole-grain (Includes foods for USDA\'s Food Distribution Program)', W, ['wheat'], ['wholemeal flour']);
i('cake-flour', 'cake flour', null, 'baking', 'Wheat flour, white, cake, enriched', W, ['wheat']);
i('self-rising-flour', 'self-rising flour', null, 'baking', 'Wheat flour, white, all-purpose, self-rising, enriched', P, ['wheat'], ['self-raising flour']);
i('cornmeal', 'cornmeal', null, 'baking', 'Cornmeal, whole-grain, yellow', W, [], ['polenta', 'corn meal']);
i('cornstarch', 'cornstarch', null, 'baking', 'Cornstarch', W, [], ['corn starch', 'cornflour']);
i('almond-flour', 'almond flour', null, 'baking', null, W, ['tree-nuts'], ['almond meal', 'ground almonds']);
i('sugar', 'sugar', null, 'baking', 'Sugars, granulated', W, [], ['granulated sugar', 'white sugar']);
i('brown-sugar', 'brown sugar', null, 'baking', 'Sugars, brown', W, [], ['light brown sugar', 'dark brown sugar']);
i('powdered-sugar', 'powdered sugar', null, 'baking', 'Sugars, powdered', P, [], ['confectioners\' sugar', 'icing sugar']);
i('honey', 'honey', null, 'baking', 'Honey', W, []);
i('maple-syrup', 'maple syrup', null, 'baking', 'Syrups, maple', W, [], ['pure maple syrup']);
i('molasses', 'molasses', null, 'baking', 'Molasses', W, []);
i('corn-syrup', 'corn syrup', null, 'baking', 'Syrups, corn, light', P, [], ['light corn syrup']);
i('baking-powder', 'baking powder', null, 'baking', 'Leavening agents, baking powder, double-acting, sodium aluminum sulfate', P, []);
i('baking-soda', 'baking soda', null, 'baking', 'Leavening agents, baking soda', W, [], ['bicarbonate of soda', 'sodium bicarbonate']);
i('yeast', 'active dry yeast', null, 'baking', 'Leavening agents, yeast, baker\'s, active dry', P, [], ['dry yeast', 'yeast', 'instant yeast']);
i('vanilla-extract', 'vanilla extract', null, 'baking', 'Vanilla extract', P, [], ['vanilla', 'pure vanilla extract']);
i('cocoa-powder', 'cocoa powder', null, 'baking', 'Cocoa, dry powder, unsweetened', P, [], ['unsweetened cocoa', 'cocoa']);
i('chocolate-chips', 'chocolate chip', 'chocolate chips', 'baking', 'Candies, semisweet chocolate', P, [], ['semisweet chocolate chips', 'semi-sweet chocolate chips']);
i('dark-chocolate', 'dark chocolate', null, 'baking', null, P, [], ['bittersweet chocolate']);
i('gelatin', 'gelatin', null, 'baking', 'Gelatins, dry powder, unsweetened', P, [], ['unflavored gelatin', 'gelatine']);
i('sweetened-condensed-milk', 'sweetened condensed milk', null, 'baking', 'Milk, canned, condensed, sweetened', P, ['milk'], ['condensed milk']);
i('evaporated-milk', 'evaporated milk', null, 'baking', 'Milk, canned, evaporated, with added vitamin D and without added vitamin A', P, ['milk']);
i('shredded-coconut', 'shredded coconut', null, 'baking', 'Nuts, coconut meat, dried (desiccated), sweetened, shredded', P, [], ['desiccated coconut', 'coconut flakes']);

// ---------------------------------------------------------------- Spices and seasonings
i('salt', 'salt', null, 'spices', 'Salt, table', W, [], ['table salt', 'fine salt']);
i('kosher-salt', 'kosher salt', null, 'spices', null, W, []);
i('sea-salt', 'sea salt', null, 'spices', null, W, [], ['flaky sea salt', 'flaky salt']);
i('black-pepper', 'black pepper', null, 'spices', 'Spices, pepper, black', W, [], ['ground black pepper', 'peppercorn|peppercorns', 'black peppercorn|black peppercorns']);
i('cumin', 'ground cumin', null, 'spices', 'Spices, cumin seed', W, [], ['cumin', 'cumin seed|cumin seeds']);
i('paprika', 'paprika', null, 'spices', 'Spices, paprika', W, [], ['sweet paprika']);
i('smoked-paprika', 'smoked paprika', null, 'spices', null, W, [], ['pimentón', 'pimenton']);
i('chili-powder', 'chili powder', null, 'spices', 'Spices, chili powder', P, [], ['chile powder']);
i('cayenne', 'cayenne pepper', null, 'spices', 'Spices, pepper, red or cayenne', W, [], ['cayenne', 'ground cayenne']);
i('red-pepper-flakes', 'red pepper flakes', null, 'spices', null, W, [], ['crushed red pepper', 'chili flakes', 'chilli flakes']);
i('ground-cinnamon', 'ground cinnamon', null, 'spices', 'Spices, cinnamon, ground', W, [], ['cinnamon']);
i('cinnamon-stick', 'cinnamon stick', 'cinnamon sticks', 'spices', null, W, []);
i('ground-nutmeg', 'ground nutmeg', null, 'spices', 'Spices, nutmeg, ground', W, [], ['nutmeg']);
i('ground-ginger', 'ground ginger', null, 'spices', 'Spices, ginger, ground', W, [], ['dried ginger']);
i('ground-cloves', 'ground cloves', null, 'spices', 'Spices, cloves, ground', W, [], ['cloves', 'whole cloves']);
i('allspice', 'ground allspice', null, 'spices', 'Spices, allspice, ground', W, [], ['allspice']);
i('turmeric', 'ground turmeric', null, 'spices', 'Spices, turmeric, ground', W, [], ['turmeric']);
i('ground-coriander', 'ground coriander', null, 'spices', 'Spices, coriander seed', W, [], ['coriander seed|coriander seeds']);
i('curry-powder', 'curry powder', null, 'spices', 'Spices, curry powder', P, []);
i('garam-masala', 'garam masala', null, 'spices', null, P, []);
i('garlic-powder', 'garlic powder', null, 'spices', 'Spices, garlic powder', W, [], ['granulated garlic']);
i('onion-powder', 'onion powder', null, 'spices', 'Spices, onion powder', W, []);
i('dried-oregano', 'dried oregano', null, 'spices', 'Spices, oregano, dried', W, [], ['oregano']);
i('dried-basil', 'dried basil', null, 'spices', 'Spices, basil, dried', W, []);
i('dried-thyme', 'dried thyme', null, 'spices', 'Spices, thyme, dried', W, []);
i('dried-rosemary', 'dried rosemary', null, 'spices', 'Spices, rosemary, dried', W, []);
i('dried-dill', 'dried dill', null, 'spices', 'Spices, dill weed, dried', W, []);
i('dried-parsley', 'dried parsley', null, 'spices', 'Spices, parsley, dried', W, [], ['parsley flakes']);
i('bay-leaf', 'bay leaf', 'bay leaves', 'spices', 'Spices, bay leaf', W, [], ['bay laurel']);
i('italian-seasoning', 'italian seasoning', null, 'spices', null, P, []);
i('cardamom', 'ground cardamom', null, 'spices', 'Spices, cardamom', W, [], ['cardamom', 'cardamom pod|cardamom pods']);
i('fennel-seed', 'fennel seed', 'fennel seeds', 'spices', 'Spices, fennel seed', W, []);
i('mustard-seed', 'mustard seed', 'mustard seeds', 'spices', 'Spices, mustard seed, ground', W, [], ['dry mustard', 'mustard powder']);
i('star-anise', 'star anise', null, 'spices', null, W, []);
i('saffron', 'saffron', null, 'spices', 'Spices, saffron', W, [], ['saffron threads']);

// ---------------------------------------------------------------- Oils, vinegars and condiments
i('olive-oil', 'olive oil', null, 'oils-condiments', 'Oil, olive, salad or cooking', W, [], ['extra-virgin olive oil', 'extra virgin olive oil', 'evoo']);
i('vegetable-oil', 'vegetable oil', null, 'oils-condiments', null, P, [], ['cooking oil', 'neutral oil']);
i('canola-oil', 'canola oil', null, 'oils-condiments', 'Oil, canola', W, [], ['rapeseed oil']);
i('coconut-oil', 'coconut oil', null, 'oils-condiments', 'Oil, coconut', P, []);
i('sesame-oil', 'sesame oil', null, 'oils-condiments', 'Oil, sesame, salad or cooking', P, ['sesame'], ['toasted sesame oil']);
i('peanut-oil', 'peanut oil', null, 'oils-condiments', 'Oil, peanut, salad or cooking', P, ['peanuts']);
i('nonstick-spray', 'cooking spray', null, 'oils-condiments', null, P, [], ['nonstick cooking spray', 'nonstick spray']);
i('white-vinegar', 'white vinegar', null, 'oils-condiments', 'Vinegar, distilled', W, [], ['distilled vinegar', 'distilled white vinegar']);
i('apple-cider-vinegar', 'apple cider vinegar', null, 'oils-condiments', 'Vinegar, cider', W, [], ['cider vinegar']);
i('red-wine-vinegar', 'red wine vinegar', null, 'oils-condiments', 'Vinegar, red wine', W, []);
i('balsamic-vinegar', 'balsamic vinegar', null, 'oils-condiments', 'Vinegar, balsamic', W, [], ['balsamic']);
i('rice-vinegar', 'rice vinegar', null, 'oils-condiments', null, P, [], ['rice wine vinegar']);
i('soy-sauce', 'soy sauce', null, 'oils-condiments', 'Soy sauce made from soy and wheat (shoyu)', P, ['soybeans'], ['shoyu']);
i('fish-sauce', 'fish sauce', null, 'oils-condiments', 'Sauce, fish, ready-to-serve', P, ['fish']);
i('worcestershire-sauce', 'worcestershire sauce', null, 'oils-condiments', 'Sauce, worcestershire', P, ['fish'], ['worcestershire']);
i('hot-sauce', 'hot sauce', null, 'oils-condiments', null, P, [], ['hot pepper sauce']);
i('sriracha', 'sriracha', null, 'oils-condiments', null, P, [], ['sriracha sauce']);
i('ketchup', 'ketchup', null, 'oils-condiments', 'Catsup', P, [], ['catsup', 'tomato ketchup']);
i('yellow-mustard', 'yellow mustard', null, 'oils-condiments', 'Mustard, prepared, yellow', P, [], ['mustard', 'prepared mustard']);
i('dijon-mustard', 'dijon mustard', null, 'oils-condiments', null, P, [], ['dijon']);
i('mayonnaise', 'mayonnaise', null, 'oils-condiments', 'Salad dressing, mayonnaise, regular', P, ['eggs'], ['mayo']);
i('barbecue-sauce', 'barbecue sauce', null, 'oils-condiments', null, P, [], ['bbq sauce']);
i('hoisin-sauce', 'hoisin sauce', null, 'oils-condiments', 'Sauce, hoisin, ready-to-serve', P, ['soybeans'], ['hoisin']);
i('oyster-sauce', 'oyster sauce', null, 'oils-condiments', 'Sauce, oyster, ready-to-serve', P, [], []);
i('salsa', 'salsa', null, 'oils-condiments', 'Sauce, salsa, ready-to-serve', P, [], ['tomato salsa']);
i('pesto', 'pesto', null, 'oils-condiments', null, P, ['milk'], ['basil pesto']);
i('peanut-butter', 'peanut butter', null, 'oils-condiments', 'Peanut butter, smooth style, with salt (Includes foods for USDA\'s Food Distribution Program)', P, ['peanuts'], ['creamy peanut butter', 'smooth peanut butter']);
i('tahini', 'tahini', null, 'oils-condiments', 'Seeds, sesame butter, tahini, from roasted and toasted kernels (most common type)', P, ['sesame'], ['sesame paste']);
i('jam', 'jam', null, 'oils-condiments', 'Jams and preserves', P, [], ['jelly', 'preserves', 'fruit preserves']);

// ---------------------------------------------------------------- Canned and jarred
i('diced-tomatoes', 'canned diced tomatoes', null, 'canned-jarred', 'Tomatoes, red, ripe, canned, packed in tomato juice', P, [], ['diced tomatoes', 'canned tomatoes']);
i('crushed-tomatoes', 'crushed tomatoes', null, 'canned-jarred', 'Tomatoes, crushed, canned', P, []);
i('tomato-paste', 'tomato paste', null, 'canned-jarred', 'Tomato products, canned, paste, without salt added (Includes foods for USDA\'s Food Distribution Program)', P, []);
i('tomato-sauce', 'tomato sauce', null, 'canned-jarred', 'Tomato products, canned, sauce', P, []);
i('marinara-sauce', 'marinara sauce', null, 'canned-jarred', 'Sauce, pasta, spaghetti/marinara, ready-to-serve', P, [], ['pasta sauce', 'spaghetti sauce']);
i('chicken-broth', 'chicken broth', null, 'canned-jarred', 'Soup, chicken broth, ready-to-serve', P, [], ['chicken stock']);
i('beef-broth', 'beef broth', null, 'canned-jarred', 'Soup, beef broth or bouillon canned, ready-to-serve', P, [], ['beef stock']);
i('vegetable-broth', 'vegetable broth', null, 'canned-jarred', null, P, [], ['vegetable stock']);
i('coconut-milk', 'coconut milk', null, 'canned-jarred', 'Nuts, coconut milk, canned (liquid expressed from grated meat and water)', P, [], ['canned coconut milk']);
i('black-beans', 'black beans', 'black beans', 'canned-jarred', 'Beans, black, mature seeds, canned, low sodium', P, [], ['black bean']);
i('kidney-beans', 'kidney beans', 'kidney beans', 'canned-jarred', 'Beans, kidney, red, mature seeds, canned, solids and liquids', P, [], ['red kidney beans', 'kidney bean']);
i('pinto-beans', 'pinto beans', 'pinto beans', 'canned-jarred', 'Beans, pinto, mature seeds, canned, solids and liquids', P, [], ['pinto bean']);
i('cannellini-beans', 'cannellini beans', 'cannellini beans', 'canned-jarred', null, P, [], ['white beans', 'cannellini bean', 'white kidney beans']);
i('chickpeas', 'chickpeas', 'chickpeas', 'canned-jarred', 'Chickpeas (garbanzo beans, bengal gram), mature seeds, canned, solids and liquids', P, [], ['garbanzo beans', 'chickpea', 'garbanzo bean']);
i('refried-beans', 'refried beans', null, 'canned-jarred', 'Refried beans, canned, traditional style', P, []);
i('canned-tuna', 'canned tuna', null, 'canned-jarred', 'Fish, tuna, light, canned in water, drained solids (Includes foods for USDA\'s Food Distribution Program)', P, ['fish'], ['tuna', 'tinned tuna']);
i('anchovies', 'anchovy', 'anchovies', 'canned-jarred', 'Fish, anchovy, european, canned in oil, drained solids', P, ['fish'], ['anchovy fillet|anchovy fillets']);
i('green-chiles', 'diced green chiles', null, 'canned-jarred', null, P, [], ['green chiles', 'canned green chiles']);
i('capers', 'capers', 'capers', 'canned-jarred', 'Capers, canned', P, [], ['caper']);
i('kalamata-olives', 'kalamata olive', 'kalamata olives', 'canned-jarred', null, P, []);
i('black-olives', 'black olive', 'black olives', 'canned-jarred', 'Olives, ripe, canned (small-extra large)', P, [], ['ripe olive|ripe olives']);
i('pickles', 'pickle', 'pickles', 'canned-jarred', 'Pickles, cucumber, dill or kosher dill', P, [], ['dill pickle|dill pickles']);
i('roasted-red-peppers', 'roasted red pepper', 'roasted red peppers', 'canned-jarred', null, P, []);
i('pumpkin-puree', 'pumpkin puree', null, 'canned-jarred', 'Pumpkin, canned, without salt', P, [], ['canned pumpkin', 'pumpkin purée']);

// ---------------------------------------------------------------- Pasta, rice and grains
i('spaghetti', 'spaghetti', null, 'pasta-grains', 'Pasta, dry, enriched', P, ['wheat']);
i('penne', 'penne', null, 'pasta-grains', 'Pasta, dry, enriched', P, ['wheat'], ['penne pasta']);
i('elbow-macaroni', 'elbow macaroni', null, 'pasta-grains', 'Pasta, dry, enriched', P, ['wheat'], ['macaroni', 'elbow pasta']);
i('fettuccine', 'fettuccine', null, 'pasta-grains', 'Pasta, dry, enriched', P, ['wheat']);
i('linguine', 'linguine', null, 'pasta-grains', 'Pasta, dry, enriched', P, ['wheat']);
i('lasagna-noodles', 'lasagna noodle', 'lasagna noodles', 'pasta-grains', 'Pasta, dry, enriched', P, ['wheat'], ['lasagna sheet|lasagna sheets']);
i('egg-noodles', 'egg noodles', 'egg noodles', 'pasta-grains', 'Noodles, egg, dry, enriched', P, ['wheat', 'eggs']);
i('rice-noodles', 'rice noodles', 'rice noodles', 'pasta-grains', 'Rice noodles, dry', P, [], ['rice vermicelli', 'rice stick noodles']);
i('couscous', 'couscous', null, 'pasta-grains', 'Couscous, dry', P, ['wheat']);
i('white-rice', 'white rice', null, 'pasta-grains', 'Rice, white, long-grain, regular, raw, enriched', W, [], ['long-grain white rice', 'long grain rice', 'rice']);
i('brown-rice', 'brown rice', null, 'pasta-grains', 'Rice, brown, long-grain, raw (Includes foods for USDA\'s Food Distribution Program)', W, []);
i('jasmine-rice', 'jasmine rice', null, 'pasta-grains', null, W, []);
i('basmati-rice', 'basmati rice', null, 'pasta-grains', null, W, []);
i('arborio-rice', 'arborio rice', null, 'pasta-grains', null, W, [], ['risotto rice']);
i('quinoa', 'quinoa', null, 'pasta-grains', 'Quinoa, uncooked', W, []);
i('rolled-oats', 'rolled oats', null, 'pasta-grains', 'Cereals, oats, regular and quick, not fortified, dry', P, [], ['old-fashioned oats', 'oats', 'oatmeal', 'quick oats']);
i('steel-cut-oats', 'steel-cut oats', null, 'pasta-grains', null, P, [], ['steel cut oats', 'irish oats']);
i('barley', 'pearl barley', null, 'pasta-grains', 'Barley, pearled, raw', W, [], ['barley']);
i('bulgur', 'bulgur', null, 'pasta-grains', 'Bulgur, dry', W, ['wheat'], ['bulgur wheat', 'bulghur']);
i('farro', 'farro', null, 'pasta-grains', null, W, ['wheat']);
i('lentils', 'lentil', 'lentils', 'pasta-grains', 'Lentils, raw', W, [], ['brown lentil|brown lentils', 'green lentil|green lentils']);
i('red-lentils', 'red lentil', 'red lentils', 'pasta-grains', null, W, []);
i('split-peas', 'split pea', 'split peas', 'pasta-grains', 'Peas, green, split, mature seeds, raw', W, []);
i('dried-black-beans', 'dried black beans', null, 'pasta-grains', 'Beans, black, mature seeds, raw', W, []);

// ---------------------------------------------------------------- Nuts, seeds and dried fruit
i('almonds', 'almond', 'almonds', 'nuts-seeds-dried-fruit', 'Nuts, almonds', W, ['tree-nuts'], ['sliced almonds', 'slivered almonds']);
i('walnuts', 'walnut', 'walnuts', 'nuts-seeds-dried-fruit', 'Nuts, walnuts, english', W, ['tree-nuts']);
i('pecans', 'pecan', 'pecans', 'nuts-seeds-dried-fruit', 'Nuts, pecans', W, ['tree-nuts']);
i('cashews', 'cashew', 'cashews', 'nuts-seeds-dried-fruit', 'Nuts, cashew nuts, raw', W, ['tree-nuts'], ['cashew nut|cashew nuts']);
i('pistachios', 'pistachio', 'pistachios', 'nuts-seeds-dried-fruit', 'Nuts, pistachio nuts, raw', W, ['tree-nuts']);
i('hazelnuts', 'hazelnut', 'hazelnuts', 'nuts-seeds-dried-fruit', 'Nuts, hazelnuts or filberts', W, ['tree-nuts'], ['filbert|filberts']);
i('macadamia-nuts', 'macadamia nut', 'macadamia nuts', 'nuts-seeds-dried-fruit', 'Nuts, macadamia nuts, raw', W, ['tree-nuts'], ['macadamia|macadamias']);
i('pine-nuts', 'pine nut', 'pine nuts', 'nuts-seeds-dried-fruit', 'Nuts, pine nuts, dried', P, [], ['pignoli']);
i('peanuts', 'peanut', 'peanuts', 'nuts-seeds-dried-fruit', 'Peanuts, all types, raw', W, ['peanuts']);
i('sesame-seeds', 'sesame seed', 'sesame seeds', 'nuts-seeds-dried-fruit', 'Seeds, sesame seeds, whole, dried', W, ['sesame']);
i('sunflower-seeds', 'sunflower seed', 'sunflower seeds', 'nuts-seeds-dried-fruit', 'Seeds, sunflower seed kernels, dried', W, []);
i('pumpkin-seeds', 'pumpkin seed', 'pumpkin seeds', 'nuts-seeds-dried-fruit', 'Seeds, pumpkin and squash seed kernels, dried', W, [], ['pepita|pepitas']);
i('chia-seeds', 'chia seed', 'chia seeds', 'nuts-seeds-dried-fruit', 'Seeds, chia seeds, dried', W, []);
i('flaxseed', 'flaxseed', null, 'nuts-seeds-dried-fruit', 'Seeds, flaxseed', W, [], ['ground flaxseed', 'flax seed|flax seeds', 'linseed']);
i('raisins', 'raisin', 'raisins', 'nuts-seeds-dried-fruit', 'Raisins, dark, seedless (Includes foods for USDA\'s Food Distribution Program)', W, []);
i('dried-cranberries', 'dried cranberry', 'dried cranberries', 'nuts-seeds-dried-fruit', 'Cranberries, dried, sweetened (Includes foods for USDA\'s Food Distribution Program)', P, [], ['craisin|craisins']);
i('dates', 'date', 'dates', 'nuts-seeds-dried-fruit', 'Dates, medjool', W, [], ['medjool date|medjool dates']);
i('dried-apricots', 'dried apricot', 'dried apricots', 'nuts-seeds-dried-fruit', 'Apricots, dried, sulfured, uncooked', P, []);

// ---------------------------------------------------------------- Frozen
i('frozen-peas', 'frozen peas', 'frozen peas', 'frozen', 'Peas, green, frozen, unprepared (Includes foods for USDA\'s Food Distribution Program)', W, [], ['peas', 'green peas', 'garden peas']);
i('frozen-corn', 'frozen corn', null, 'frozen', 'Corn, sweet, yellow, frozen, kernels cut off cob, unprepared (Includes foods for USDA\'s Food Distribution Program)', W, []);
i('frozen-spinach', 'frozen spinach', null, 'frozen', 'Spinach, frozen, chopped or leaf, unprepared (Includes foods for USDA\'s Food Distribution Program)', W, []);
i('frozen-mixed-vegetables', 'frozen mixed vegetables', null, 'frozen', 'Vegetables, mixed, frozen, unprepared', P, [], ['mixed vegetables']);
i('frozen-berries', 'frozen mixed berries', null, 'frozen', null, W, [], ['frozen berries']);
i('puff-pastry', 'puff pastry', null, 'frozen', null, P, ['wheat'], ['puff pastry sheet|puff pastry sheets']);
i('pie-crust', 'pie crust', 'pie crusts', 'frozen', null, P, ['wheat'], ['pie dough', 'pie shell|pie shells']);
i('vanilla-ice-cream', 'vanilla ice cream', null, 'frozen', 'Ice creams, vanilla', P, ['milk'], ['ice cream']);

// ---------------------------------------------------------------- Beverages, wine and spirits used in cooking
i('dry-white-wine', 'dry white wine', null, 'beverages', 'Alcoholic beverage, wine, table, white', P, [], ['white wine']);
i('dry-red-wine', 'dry red wine', null, 'beverages', 'Alcoholic beverage, wine, table, red', P, [], ['red wine']);
i('beer', 'beer', null, 'beverages', 'Alcoholic beverage, beer, regular, all', P, []);
i('orange-juice', 'orange juice', null, 'beverages', 'Orange juice, raw (Includes foods for USDA\'s Food Distribution Program)', W, []);
i('apple-juice', 'apple juice', null, 'beverages', 'Apple juice, canned or bottled, unsweetened, without added ascorbic acid', P, []);
i('coffee', 'brewed coffee', null, 'beverages', 'Beverages, coffee, brewed, prepared with tap water', W, [], ['coffee', 'strong coffee']);
i('almond-milk', 'almond milk', null, 'beverages', 'Beverages, almond milk, unsweetened, shelf stable', P, ['tree-nuts']);
i('soy-milk', 'soy milk', null, 'beverages', null, P, ['soybeans'], ['soymilk']);

// ---------------------------------------------------------------- Other (refrigerated plant proteins and the rest)
i('tofu', 'tofu', null, 'other', 'Tofu, raw, firm, prepared with calcium sulfate', P, ['soybeans'], ['firm tofu', 'extra-firm tofu', 'bean curd']);
i('tempeh', 'tempeh', null, 'other', 'Tempeh', P, ['soybeans']);
i('miso', 'miso', null, 'other', 'Miso', P, ['soybeans'], ['miso paste', 'white miso']);
i('water', 'water', null, 'other', null, W, [], ['cold water', 'warm water', 'hot water', 'boiling water', 'ice water']);
i('ice', 'ice', null, 'other', null, W, [], ['ice cube|ice cubes']);

export default ingredients;
