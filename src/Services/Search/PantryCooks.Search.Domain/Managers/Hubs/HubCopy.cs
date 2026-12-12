using PantryCooks.Catalog.Contracts;

namespace PantryCooks.Search.Domain.Managers.Hubs;

/// <summary>One hub's words: the sentence under its title, and the paragraphs of its "About" section.</summary>
/// <param name="Lede">One sentence, under the title and in the page's description.</param>
/// <param name="Paragraphs">What the hub is, in prose. Never a list of the recipes: the grid below it is that.</param>
public sealed record HubWords(string Lede, IReadOnlyList<string> Paragraphs);

/// <summary>
/// The landing copy of every hub (RP.1.18, BR-02): written for each of Catalog's starter cuisine, main-ingredient and
/// occasion terms, because a hub with a heading and a grid and nothing else is the bare list the prompt's restriction
/// refuses (<c>.claude/rules/seo-ssr.md</c>, "Hubs carry unique landing copy, never a bare list").
/// </summary>
/// <remarks>
/// <para>
/// <b>Search's own words</b>, as the bylines (PC-181), the facets' labels and the home feed's row headings are: one
/// place that says what a hub reads, so the API answers words a page shows rather than keys a page would have to
/// translate. Editorial owns hub copy in the service catalogue, and this is where that copy lives until Editorial
/// exists to write it (PC-213).
/// </para>
/// <para>
/// Nothing here is a claim. A cuisine and a main ingredient are labels to browse by; an occasion is a reason to
/// cook, never advice, and never a statement that a recipe meets anyone's religious or dietary rules — which is why
/// the holidays say so in their own words. No brand names, no health, no nutrition, no allergen conclusion.
/// </para>
/// <para>
/// A term with nothing written here still gets a hub, whose words are composed from its own library instead
/// (<see cref="HubFactWords"/>, PC-214) — a term an editor adds at RP.4.5 cannot wait for someone to write a
/// paragraph. <c>HubCopyTests</c> fails when a starter term of the three facets has no written copy, so the
/// composed words stay the floor and never the norm.
/// </para>
/// </remarks>
public static class HubCopy
{
    /// <summary>The words written for a term, or null when none are and its own facts must speak.</summary>
    public static HubWords? Written(string facet, string key) =>
        Entries.TryGetValue(Id(facet, key), out var words) ? words : null;

    /// <summary>Every term that has written copy, as <c>facet|key</c>: what the guard test reads.</summary>
    public static IReadOnlyCollection<string> Ids => Entries.Keys;

    private static string Id(string facet, string key) => $"{facet}|{key}";

    private static KeyValuePair<string, HubWords> Hub(string facet, string key, string lede, params string[] paragraphs) =>
        new(Id(facet, key), new HubWords(lede, paragraphs));

    private static readonly Dictionary<string, HubWords> Entries = new KeyValuePair<string, HubWords>[]
    {
        // Cuisines: where a dish is from, as our editors tag it.
        Hub(TaxonomyFacets.Cuisine, "american",
            "Diner breakfasts, backyard grilling, sheet-pan suppers and the baking everybody grew up on.",
            "American cooking is regional before it is anything else: chowder in New England, barbecue in the Carolinas and Texas, chiles in the Southwest, a casserole in the Midwest. What they share is a short shopping list and a method that forgives a cook who is doing three things at once."),
        Hub(TaxonomyFacets.Cuisine, "british",
            "Roasts, pies, puddings and the tea-time baking that goes with them.",
            "British home cooking is built on a hot oven and a long, quiet braise: a joint with its vegetables underneath, a stew under pastry, a crumble that uses whatever fruit is going over. The baking is the other half of it, and most of it wants nothing more complicated than flour, butter and patience."),
        Hub(TaxonomyFacets.Cuisine, "cajun-creole",
            "Roux, the trinity, and the one-pot cooking of south Louisiana.",
            "Cajun and Creole kitchens start in the same place — onion, celery and green pepper in fat — and go different ways from there: Cajun country cooking is rustic and dark-roux deep, Creole New Orleans cooking took in tomatoes, butter and French technique. Gumbo, jambalaya and étouffée all reward a cook who stirs the roux a few minutes longer than feels necessary."),
        Hub(TaxonomyFacets.Cuisine, "caribbean",
            "Jerk, curries, rice and peas, and plenty of fresh lime and allspice.",
            "The islands share a pantry — scotch bonnet, allspice, thyme, coconut, plantain, beans and rice — and each has its own way with it, from Jamaican jerk to Trinidadian curry to a Cuban sofrito. Marinades do most of the work, so this is food to start the night before and finish quickly."),
        Hub(TaxonomyFacets.Cuisine, "chinese",
            "Stir-fries, braises, dumplings and noodles, from a handful of regional traditions.",
            "China is not one cuisine: Sichuan heat and numbing pepper, Cantonese steaming and roasting, the wheat noodles and vinegar of the north, the sweeter braises of Shanghai. Much of it is quick at the stove and slow in the preparation, so read a recipe through before you light the burner."),
        Hub(TaxonomyFacets.Cuisine, "eastern-european",
            "Dumplings, soups, cabbage, sour cream and slow-cooked meat.",
            "From Poland to Hungary to Ukraine, this is cold-weather cooking: beetroot and cabbage, rye and potato, paprika and dill, and a spoonful of something sour to finish. Much of it makes more than one meal on purpose, and most of it is better on the second day."),
        Hub(TaxonomyFacets.Cuisine, "filipino",
            "Adobo, sinigang, pancit and the sweet-sour-salty balance they turn on.",
            "Filipino cooking leans on vinegar, soy, calamansi and fish sauce, and is unafraid to put sour, salty and sweet in the same mouthful. Adobo alone is a dozen recipes depending on whose grandmother wrote it, and most of them improve while they sit."),
        Hub(TaxonomyFacets.Cuisine, "french",
            "Braises, sauces, tarts and the techniques the rest of the kitchen borrowed.",
            "French home cooking is less about luxury than about order: brown the meat properly, build the sauce in the same pan, let it go quietly for an hour. Learn one dish well and the method carries over to a dozen others."),
        Hub(TaxonomyFacets.Cuisine, "german",
            "Schnitzel, sausages, braised red cabbage, dumplings and dark bread.",
            "German cooking rewards a cook who likes a clear plan: something crisp, something braised, something sharp alongside. Much of it is a weeknight supper rather than an occasion, and the baking runs from pretzels to yeasted fruit cakes."),
        Hub(TaxonomyFacets.Cuisine, "greek",
            "Olive oil, lemon, oregano, roasted vegetables and slow-cooked lamb.",
            "Greek cooking is generous with olive oil and sparing with everything else, which is why so few ingredients taste of so much. A tray of vegetables in the oven, a bowl of beans, a grill and a lemon will get you most of the way."),
        Hub(TaxonomyFacets.Cuisine, "indian",
            "Curries, dals, breads and rice, and the spice work that holds them together.",
            "Indian cooking covers a subcontinent: coconut and tamarind in the south, wheat and dairy in the north, mustard oil in the east, and vegetarian cooking as a tradition in its own right rather than an afterthought. The spices are the method: bloom them in fat, and the rest is mostly waiting."),
        Hub(TaxonomyFacets.Cuisine, "irish",
            "Stews, soda bread, potatoes and a lot of butter.",
            "Irish home cooking is plain in the best sense: good lamb or beef, root vegetables, oats and dairy, cooked long and seasoned simply. Soda bread is the quickest loaf of the lot, since it rises without yeast and goes in while the stew is still on the heat."),
        Hub(TaxonomyFacets.Cuisine, "italian",
            "Pasta, risotto, slow ragùs, and the few good ingredients they depend on.",
            "Italian cooking is regional and stubborn about it — butter and rice in the north, tomato and olive oil in the south — and nearly all of it starts with a short shopping list bought well. Pasta is weeknight food; the braises and the baking are for a Sunday with the oven on."),
        Hub(TaxonomyFacets.Cuisine, "japanese",
            "Rice, dashi, grilled fish, noodles and the small dishes around them.",
            "Japanese home cooking is built on a few staples — rice, dashi, soy, mirin, miso — that turn into dozens of meals once they are in the cupboard. It rewards exact cutting more than hard cooking, and a dish is often assembled rather than simmered."),
        Hub(TaxonomyFacets.Cuisine, "korean",
            "Barbecue, stews, banchan and the fermented chilli and cabbage beside them.",
            "Korean meals arrive as a table rather than a plate: something grilled or stewed, rice, and several small dishes that keep for days in the fridge. Gochujang, gochugaru, soy and sesame do most of the seasoning, so one shop sets you up for the whole collection."),
        Hub(TaxonomyFacets.Cuisine, "latin-american",
            "Beans, corn, slow-braised meat, salsas and plenty of citrus.",
            "From Peruvian ceviche to Argentine asado to Colombian arepas, these cuisines share corn, beans, chillies and lime and differ in almost everything else. Much of it is built for a crowd and a long afternoon, which is how it is usually eaten."),
        Hub(TaxonomyFacets.Cuisine, "mediterranean",
            "Vegetables, olive oil, pulses, grains and fish, cooked simply.",
            "This is the cooking of the whole basin rather than one country: a plate of vegetables dressed well, a pot of beans, a whole fish, bread to finish it. It is the easiest cuisine here to cook from a pantry, because most of it is store-cupboard food with something fresh on top."),
        Hub(TaxonomyFacets.Cuisine, "mexican",
            "Tacos, salsas, moles, beans and the chillies behind all of them.",
            "Mexican cooking is a chilli library and a stack of tortillas: toast the dried chillies, blend the salsa, and the same technique makes a quick weeknight taco or a mole that takes a whole day. Masa, lime, cumin and coriander are the other half of the shopping list."),
        Hub(TaxonomyFacets.Cuisine, "middle-eastern",
            "Flatbreads, pulses, grilled meat, herbs by the bunch and tahini.",
            "From the Levant to the Gulf, this is food built for sharing: dips and salads in the middle of the table, something grilled or slow-roasted beside them, and bread instead of cutlery. Lemon, garlic, sumac, pomegranate and parsley are what make it taste bright rather than heavy."),
        Hub(TaxonomyFacets.Cuisine, "north-african",
            "Tagines, couscous, preserved lemon, harissa and warm spice blends.",
            "Moroccan, Tunisian and Algerian cooking put sweet and savoury in the same pot without apology: lamb with apricots, chicken with olives and lemon, chickpeas with cinnamon and cumin. A tagine is mostly unattended time, so it suits an afternoon when you are home anyway."),
        Hub(TaxonomyFacets.Cuisine, "southern",
            "Fried chicken, biscuits, greens, cornbread and slow barbecue.",
            "Southern cooking in the United States is a tradition of making much out of little, and of cooking for more people than are expected. Buttermilk, cornmeal, pork fat and a cast-iron pan appear again and again, and much of it doubles without trouble."),
        Hub(TaxonomyFacets.Cuisine, "spanish",
            "Tapas, rice dishes, pulses and cured pork, with good olive oil throughout.",
            "Spanish cooking is regional — rice in Valencia, seafood in Galicia, stews in Castile — and nearly all of it keeps the ingredient list short so the ingredients can be good. A few small plates make a meal, and a paella or a bean stew feeds a table from one pan."),
        Hub(TaxonomyFacets.Cuisine, "thai",
            "Curries, salads, noodles and the sour, salty, sweet and hot balance between them.",
            "Thai cooking is about adjusting at the end: taste, then more lime, more fish sauce, more palm sugar, more chilli, until the four meet. A curry is fast once its paste is made, and a paste keeps in the freezer."),
        Hub(TaxonomyFacets.Cuisine, "vietnamese",
            "Pho, fresh herbs, rice noodles, grilled meat and dipping sauces.",
            "Vietnamese cooking is light-handed and herb-heavy: a mountain of mint, coriander and basil on the table, something grilled or simmered, and a sauce to dip it in. The broths take hours and almost no attention; everything else is weeknight quick."),

        // Main ingredients: what a dish is mostly made of. A label to browse by, never an allergen or a diet.
        Hub(TaxonomyFacets.MainIngredient, "chicken",
            "The most versatile bird in the kitchen: roasted whole, braised in pieces, or quick in a pan.",
            "Chicken earns its place by being four different ingredients at once — thighs for braises and curries, breasts for a fast supper, wings for a crowd, and a carcass for stock. A recipe usually names the cut it was written for, and the cut is most of the decision."),
        Hub(TaxonomyFacets.MainIngredient, "turkey",
            "Not only in November: cutlets, mince, thighs and the whole bird.",
            "A whole turkey is a holiday project, but the rest of the bird is weeknight food — mince for meatballs and chilli, thighs for a braise, cutlets for a fast pan supper. The leftovers are worth planning for; they are usually the better meal."),
        Hub(TaxonomyFacets.MainIngredient, "beef",
            "Steaks and quick stir-fries at one end, long braises and ragùs at the other.",
            "Beef splits neatly in two: the tender cuts that want high heat and a few minutes, and the hard-working cuts that want low heat and a few hours. Pick by the time you have rather than the price, since the slow cuts are usually the cheaper ones."),
        Hub(TaxonomyFacets.MainIngredient, "pork",
            "Chops, shoulder, belly, sausages and bacon in nearly everything else.",
            "Pork shoulder is the most forgiving large cut in the kitchen: it goes into the oven or the slow cooker and comes out as four different meals. Chops and sausages are the quick end of it, and sweet-and-sour and spiced treatments suit pork better than any other meat."),
        Hub(TaxonomyFacets.MainIngredient, "lamb",
            "Slow shoulder and leg, quick chops, and mince for koftas and pies.",
            "Lamb takes strong company — garlic, lemon, cumin, mint, anchovy, rosemary — and does not get lost in it. A shoulder is the most hands-off cut of it, and mince the quickest."),
        Hub(TaxonomyFacets.MainIngredient, "fish",
            "Fillets in a pan, a whole fish in the oven, and chowders and curries besides.",
            "Fish is the quickest protein in the kitchen, and the skill is in not cooking it a minute longer than it needs. What is on the counter depends on where you live, so read a named species as a starting point."),
        Hub(TaxonomyFacets.MainIngredient, "shellfish",
            "Prawns, mussels, clams, crab and scallops, mostly cooked fast and hot.",
            "Shellfish cooks in moments and tells you when it is done: mussels and clams open, prawns curl and turn opaque, scallops take two minutes and no more. A pan of mussels is among the cheapest meals there is, and the quickest."),
        Hub(TaxonomyFacets.MainIngredient, "eggs",
            "Breakfast, supper and the thing to cook when the fridge is nearly empty.",
            "Eggs are the fastest meal in the house and the backbone of a lot of baking: an omelette or a shakshuka at night, a custard or a cake at the weekend. Temperature and timing are the whole difference between a good egg and a rubbery one."),
        Hub(TaxonomyFacets.MainIngredient, "tofu-tempeh",
            "Soy protein that takes on whatever you season it with.",
            "Tofu and tempeh both want a firm hand: press and dry the tofu, steam or simmer the tempeh, then brown either properly before the sauce goes in. Done that way they hold their shape in a curry, a stir-fry or a tray bake instead of falling apart."),
        Hub(TaxonomyFacets.MainIngredient, "beans-legumes",
            "Chickpeas, lentils, black beans and the rest of the cupboard.",
            "Pulses are the cheapest filling ingredient in the kitchen and the most patient: a pot of them simmers while you do something else, and they are better reheated. Dried or tinned both work, and a recipe says which it was written for."),
        Hub(TaxonomyFacets.MainIngredient, "pasta",
            "Quick weeknight sauces, baked dishes and the long ragùs worth a Sunday.",
            "Pasta is a technique as much as an ingredient: salt the water properly, keep a cup of it back, and finish the sauce with the pasta in the pan rather than on top of it. A weeknight sauce is often made in the time the water takes to boil."),
        Hub(TaxonomyFacets.MainIngredient, "rice",
            "Pilafs, risottos, fried rice, biryanis and plain rice done well.",
            "Every rice dish turns on two things, the variety and the ratio, so a recipe names both rather than leaving you to guess. Leftover rice is an ingredient of its own, and fried rice is what it is for."),
        Hub(TaxonomyFacets.MainIngredient, "grains",
            "Barley, farro, bulgur, polenta, oats and the salads and porridges they make.",
            "Grains do what pasta and rice do, with more chew and more patience: a bowl of farro keeps its texture in a salad for a day, and polenta turns from soft to sliceable overnight. Most cook unattended in plenty of salted water, so they fit around the rest of the meal."),
        Hub(TaxonomyFacets.MainIngredient, "potatoes",
            "Roasted, mashed, fried, in soups and under almost everything else.",
            "The potato you buy decides the recipe: floury ones for roasting and mashing, waxy ones for salads and gratins. A recipe says which it was written for, and either way a potato is among the cheapest things in the shop."),
        Hub(TaxonomyFacets.MainIngredient, "vegetables",
            "Vegetables as the main event, not the side plate.",
            "A tray of roasted vegetables, a braised pot, a gratin or a pile of greens with something sharp on top will carry a meal on its own. It is cooking organised around what is good now rather than what is cheap all year, so expect a bit of substituting."),
        Hub(TaxonomyFacets.MainIngredient, "mushrooms",
            "Fried, roasted, in soups, in ragùs and in pies.",
            "Mushrooms want a hot pan and room to breathe: crowd them and they steam, give them space and they brown and taste of far more. Dried mushrooms and their soaking liquid make a vegetarian braise taste long-cooked."),
        Hub(TaxonomyFacets.MainIngredient, "cheese",
            "Baked, melted, grated through pasta, or the whole point of the dish.",
            "Cheese is the shortest route to a satisfying meal: a gratin, a toasted sandwich, a cheese sauce, a baked round to tear bread through. The one in your fridge may not be the one on the page, so read a named cheese as a guide to how it melts."),
        Hub(TaxonomyFacets.MainIngredient, "fruit",
            "Crumbles, tarts, compotes and the savoury dishes fruit turns up in.",
            "Fruit is the most seasonal thing in the kitchen: stone fruit in summer, apples and pears in autumn, citrus in winter, and a recipe is usually happy to take whatever is ripe. Not all of it is dessert — fruit beside pork, duck or cheese is not."),
        Hub(TaxonomyFacets.MainIngredient, "chocolate",
            "Cakes, brownies, puddings, biscuits and a few things that are barely baking at all.",
            "Chocolate baking is unforgiving about weighing and temperature and forgiving about decoration. Where a recipe names a percentage of cocoa solids, use it: a sweeter or darker bar changes the result."),

        // Occasions: a reason to cook. Never advice, and never a claim that a recipe meets anyone's rules.
        Hub(TaxonomyFacets.Occasion, "weeknight",
            "Supper on a work night: short lists, one pan where possible, and no long waits.",
            "This is what a cook reaches for between six and seven: a stir-fry, a tray bake, a pasta, a pot of beans. Check the total time on each card before you commit — it is the author's own, and the quickest kinds of supper are on the table in twenty minutes."),
        Hub(TaxonomyFacets.Occasion, "meal-prep",
            "Cook once, eat several times: dishes that keep, reheat and portion well.",
            "What makes a recipe good for meal prep is not that it is big but that it survives the fridge — braises, grains, roasted vegetables, sauces and anything that was better on the second day anyway. The long braises and the trays of grains are what reheat without turning to mush."),
        Hub(TaxonomyFacets.Occasion, "entertaining",
            "Food for guests: made ahead, finished quickly, served from the middle of the table.",
            "The best food for company is done before anyone arrives: braises, trays, boards and anything happy sitting for twenty minutes. Each card shows its time and difficulty, which is usually the fastest way to decide what fits the evening you have."),
        Hub(TaxonomyFacets.Occasion, "potluck",
            "Dishes that travel, feed a crowd and taste as good at room temperature.",
            "A potluck dish has to survive a car journey and an hour on a side table, which rules out anything crisp and most things that need a sauce poured over at the last second. Salads with sturdy ingredients, bakes, beans and traybakes all do well, and all of them scale up."),
        Hub(TaxonomyFacets.Occasion, "picnic",
            "Cold food that packs flat, keeps its shape and is eaten with your hands.",
            "Pastry, frittata, sandwiches, pickles and a sturdy salad are what fit in a basket and still look like food on arrival. Keep anything with dairy or eggs properly cold on the way, and dress the salads when you get there rather than before you leave."),
        Hub(TaxonomyFacets.Occasion, "game-day",
            "Things to eat standing up, with a match on and one hand busy.",
            "Dips, wings, chilli, nachos and anything else that works in batches and forgives a late start. Making it in the morning and warming it when the crowd arrives is the whole trick."),
        Hub(TaxonomyFacets.Occasion, "birthday",
            "Cakes, bakes and the meal around them.",
            "A birthday menu is one big centrepiece and as little last-minute work as possible; a cake's own notes say how far ahead it can be made and iced. The savoury side of it is food that stretches when two more people turn up."),
        Hub(TaxonomyFacets.Occasion, "date-night",
            "Two portions, a bit of a project, and nothing that keeps you at the stove all evening.",
            "This is cooking with somebody rather than for somebody: a pan sauce, a shared board, a dessert that is mostly assembly. None of it needs a second oven or a fourth pan."),
        Hub(TaxonomyFacets.Occasion, "christmas",
            "The roast, the sides, the baking and what to do with the leftovers.",
            "Christmas cooking is a timing problem more than a cooking problem: what can be made days ahead, what freezes, and what has to be done on the morning. Read a recipe's times before you plan the day, and keep the leftovers in mind — they are half the point."),
        Hub(TaxonomyFacets.Occasion, "thanksgiving",
            "The bird, the stuffing, the sides, the pies and the day after.",
            "Almost everything on a Thanksgiving table can be made before Thursday; a recipe's own times and notes say which. Check the oven temperatures against each other before you plan the day: two dishes that disagree by fifty degrees are the usual reason dinner runs late."),
        Hub(TaxonomyFacets.Occasion, "easter",
            "Spring lamb, eggs, baking and the first proper vegetables of the year.",
            "Easter cooking catches the turn of the season: lamb and ham, asparagus and new potatoes, and a lot of eggs and butter in the baking. Much of it is made the day before and finished while everyone is sitting down."),
        Hub(TaxonomyFacets.Occasion, "hanukkah",
            "Latkes, sufganiyot and the rest of the frying.",
            "Recipes our editors have tagged for Hanukkah, which is mostly a celebration of things cooked in oil. The tag is a label to browse by and nothing more: whether a recipe suits your own kitchen and its rules is for you to judge from the ingredients, since nothing here certifies that it is kosher."),
        Hub(TaxonomyFacets.Occasion, "passover",
            "Seder dishes and the week of cooking without leavened bread.",
            "Recipes our editors have tagged for Passover: brisket, soups, and baking that works without flour or raising agents. The tag is a label to browse by, not a certification — read the ingredients yourself and judge against the rules your own kitchen keeps, because nothing here confirms that a recipe is kosher for Passover."),
        Hub(TaxonomyFacets.Occasion, "lunar-new-year",
            "Dumplings, whole fish, noodles and the dishes eaten for what they mean.",
            "Lunar New Year menus differ by family and by region, and many of the dishes are chosen for what their names and shapes stand for as much as how they taste. The recipes here are tagged by our editors; what belongs on your own table is yours to decide."),
        Hub(TaxonomyFacets.Occasion, "ramadan",
            "Dishes for iftar and suhoor: dates, soups, pastries and food that keeps well.",
            "Recipes our editors have tagged for Ramadan, the sort of thing that breaks a fast gently or holds a household until the evening. The tag is a label to browse by and makes no claim about any recipe: whether it is halal, and whether it suits your household, is for you to judge from the ingredients."),
        Hub(TaxonomyFacets.Occasion, "diwali",
            "Sweets, snacks and the festival cooking around them.",
            "Diwali cooking runs to mithai, fried snacks and a table of small dishes, and much of it is made in batches over several days. These recipes are tagged by our editors, and what each family makes varies by region and by household."),
        Hub(TaxonomyFacets.Occasion, "fourth-of-july",
            "Grilling, sides for a crowd, and dessert that survives the heat.",
            "A Fourth of July menu is a grill, several things that were made this morning, and a cooler. It is food that scales up, travels to a park, and tastes right at room temperature."),
        Hub(TaxonomyFacets.Occasion, "halloween",
            "Pumpkin and squash, toffee, and food for a houseful of visitors.",
            "Halloween cooking is seasonal more than it is spooky: squash, apples, toffee, cinnamon, and a pot of something warm for the doorstep shift. The baking is the kind that hands round in paper cases."),
    }.ToDictionary(StringComparer.Ordinal);
}
