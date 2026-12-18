using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Managers.Samples;

/// <summary>
/// A handful of recipes a developer's own machine can be filled with, so the loop a recipe takes — published, into
/// Search's copy, onto the home page, counted when it is read — can be watched end to end without hand-writing one
/// through the editors' API first.
/// </summary>
/// <remarks>
/// <para>
/// **Development only, and only into an empty library** (<see cref="SampleRecipeOptions"/>). They are written
/// through the editors' own facade, so every rule a real recipe passes they pass too: the slug, the groups, the
/// times, the terms, the publication and its event. Nothing here is a fixture that skips a check.
/// </para>
/// <para>
/// They carry no author, which is what an editorial recipe has today (PC-181), and no picture: Media has no bytes
/// for them, and a recipe with an asset id Media has never published would be refused (PC-100). So the home page's
/// cards draw their fallback panel, which is worth seeing too.
/// </para>
/// <para>
/// The set is chosen to fill every row of the home feed: all six are editorial, so the test kitchen's row is never
/// empty; two are marked tested, so the row's order can be read; and the seasons are split across winter and summer,
/// so the seasonal row is visibly a filter rather than a list of everything.
/// </para>
/// </remarks>
public static class SampleRecipes
{
    /// <summary>One sample recipe: what the editors' routes would be sent for it.</summary>
    /// <param name="Title">Its title.</param>
    /// <param name="Slug">Its slug.</param>
    /// <param name="Summary">The sentence under the title.</param>
    /// <param name="Tested">Whether the test kitchen's mark is put on it after it is published.</param>
    /// <param name="TesterNotes">
    /// What the kitchen found, where it is tested (ED-01, RP.4.2), so a development library shows what the notes
    /// beside the badge look like. Cooking advice and nothing else.
    /// </param>
    /// <param name="Create">The draft, with everything a save would set.</param>
    public sealed record Sample(
        string Title, string Slug, string Summary, bool Tested, string? TesterNotes, CreateRecipeViewModel Create);

    public static IReadOnlyList<Sample> All { get; } =
    [
        Build(
            "Winter Root Vegetable Traybake",
            "winter-root-vegetable-traybake",
            "One tray, an hour, and whatever roots are in the bottom of the fridge.",
            tested: true,
            difficulty: "easy",
            times: new RecipeTimesViewModel(PrepMinutes: 15, CookMinutes: 45),
            servings: 4,
            yieldText: "Serves 4 as a main, 6 alongside",
            seasons: ["winter"],
            cuisines: ["british"],
            courses: ["main-dish"],
            lines:
            [
                "600 g carrots, parsnips and swede, cut into chunks",
                "2 red onions, cut into wedges",
                "3 tbsp olive oil",
                "2 tsp wholegrain mustard",
                "1 tbsp honey",
                "A few sprigs of thyme",
                "Salt and black pepper",
            ],
            steps:
            [
                ("Heat the oven to 200°C fan. Put a large roasting tray in to warm.", null),
                ("Toss the roots and onions with the oil, mustard, honey and thyme, and season well.", null),
                ("Tip onto the hot tray in one layer and roast for 45 minutes, turning once, until the edges catch.", 2700),
                ("Taste, add more salt if it needs it, and serve straight from the tray.", null),
            ],
            testerNotes:
                "We cooked this five times. The tray has to be hot before the vegetables go in, or they steam and "
                + "never catch; cut everything to the same size and leave room between the pieces. Swede takes "
                + "longest, so start it a few minutes ahead if your chunks are generous."),

        Build(
            "Weeknight Chicken Traybake",
            "weeknight-chicken-traybake",
            "Chicken thighs, peppers and potatoes in one tray, on the table in under an hour.",
            tested: true,
            difficulty: "easy",
            times: new RecipeTimesViewModel(PrepMinutes: 10, CookMinutes: 40),
            servings: 4,
            yieldText: "Serves 4",
            seasons: [],
            cuisines: ["mediterranean"],
            courses: ["main-dish"],
            lines:
            [
                "8 bone-in chicken thighs, skin on",
                "500 g new potatoes, halved",
                "2 red peppers, cut into thick strips",
                "1 lemon, cut into wedges",
                "3 tbsp olive oil",
                "2 tsp smoked paprika",
                "4 cloves garlic, bashed",
            ],
            steps:
            [
                ("Heat the oven to 200°C fan.", null),
                ("Toss the potatoes, peppers, lemon and garlic with the oil and paprika in a large tray.", null),
                ("Sit the chicken on top, skin up, season the skin, and roast for 40 minutes until the skin is crisp.", 2400),
                ("Rest for 5 minutes, then spoon the pan juices over everything.", 300),
            ],
            testerNotes:
                "Skin-on thighs, and dry them before they go in: wet skin will not crisp whatever the oven is "
                + "doing. Our tray needed the full forty minutes and the potatoes wanted turning once at twenty."),

        Build(
            "Lemon Garlic Butter Salmon",
            "lemon-garlic-butter-salmon",
            "Fifteen minutes from fridge to plate, and the pan makes its own sauce.",
            tested: false,
            difficulty: "easy",
            times: new RecipeTimesViewModel(PrepMinutes: 5, CookMinutes: 10),
            servings: 2,
            yieldText: "Serves 2",
            seasons: [],
            cuisines: ["french"],
            courses: ["main-dish"],
            lines:
            [
                "2 salmon fillets, skin on",
                "30 g butter",
                "2 cloves garlic, finely sliced",
                "1 lemon, half juiced and half in wedges",
                "A handful of parsley, chopped",
                "Salt and black pepper",
            ],
            steps:
            [
                ("Pat the salmon dry and season both sides.", null),
                ("Fry skin down in a hot dry pan for 6 minutes without moving it, until the skin lifts away cleanly.", 360),
                ("Turn, drop in the butter and garlic, and spoon the foaming butter over for 2 minutes.", 120),
                ("Squeeze in the lemon juice, scatter the parsley, and serve with the wedges.", null),
            ]),

        Build(
            "Slow-Cooked Beef Ragù",
            "slow-cooked-beef-ragu",
            "Three hours of doing almost nothing, and a sauce that feeds you twice.",
            tested: false,
            difficulty: "medium",
            times: new RecipeTimesViewModel(PrepMinutes: 20, CookMinutes: 180),
            servings: 6,
            yieldText: "Serves 6, and freezes well",
            seasons: ["winter"],
            cuisines: ["italian"],
            courses: ["main-dish"],
            lines:
            [
                "1 kg beef shin, cut into large pieces",
                "2 onions, finely chopped",
                "2 carrots, finely chopped",
                "2 sticks celery, finely chopped",
                "3 cloves garlic, crushed",
                "2 tbsp tomato purée",
                "400 g tin chopped tomatoes",
                "250 ml red wine",
                "2 bay leaves",
                "Olive oil, salt and black pepper",
            ],
            steps:
            [
                ("Brown the beef hard in oil, in batches, and set aside. Do not crowd the pan.", null),
                ("Soften the onion, carrot and celery in the same pan for 10 minutes, then add the garlic and purée.", 600),
                ("Pour in the wine and scrape the base clean, then add the tomatoes, bay and the beef with its juices.", null),
                ("Cover and cook at 150°C fan for 3 hours, until the beef falls apart under a spoon.", 10800),
                ("Shred the beef into the sauce, taste for salt, and serve over pasta or polenta.", null),
            ]),

        Build(
            "Charred Summer Courgette Salad",
            "charred-summer-courgette-salad",
            "Courgettes blackened on the griddle, dressed while they are still warm.",
            tested: false,
            difficulty: "easy",
            times: new RecipeTimesViewModel(PrepMinutes: 10, CookMinutes: 10),
            servings: 4,
            yieldText: "Serves 4 as a side",
            seasons: ["summer"],
            cuisines: ["mediterranean"],
            courses: ["salad"],
            lines:
            [
                "4 courgettes, sliced lengthways",
                "2 tbsp olive oil",
                "1 lemon, zested and juiced",
                "1 clove garlic, crushed",
                "A handful of mint leaves, torn",
                "50 g feta, crumbled",
                "Salt and black pepper",
            ],
            steps:
            [
                ("Heat a griddle pan until it is smoking.", null),
                ("Brush the courgettes with half the oil and griddle for 2 minutes a side, until well marked.", 240),
                ("Whisk the rest of the oil with the lemon and garlic, and dress the courgettes while warm.", null),
                ("Scatter with mint and feta, and leave for 10 minutes before serving.", 600),
            ]),

        Build(
            "Chocolate Olive Oil Cake",
            "chocolate-olive-oil-cake",
            "One bowl, no butter, and better on the second day.",
            tested: false,
            difficulty: "easy",
            times: new RecipeTimesViewModel(PrepMinutes: 15, CookMinutes: 45, RestMinutes: 30),
            servings: 10,
            yieldText: "One 23 cm cake",
            seasons: [],
            cuisines: ["italian"],
            courses: ["dessert"],
            lines:
            [
                "150 ml olive oil, plus more for the tin",
                "50 g cocoa powder",
                "125 ml boiling water",
                "2 tsp vanilla extract",
                "150 g ground almonds",
                "200 g caster sugar",
                "3 eggs",
                "1/2 tsp bicarbonate of soda",
                "A pinch of salt",
            ],
            steps:
            [
                ("Heat the oven to 170°C fan and oil a 23 cm springform tin.", null),
                ("Whisk the cocoa with the boiling water until smooth, then stir in the vanilla and leave to cool.", null),
                ("Beat the oil, sugar and eggs for 3 minutes until thick, then fold in the almonds, bicarbonate and salt.", 180),
                ("Fold in the cocoa mixture, pour into the tin, and bake for 45 minutes until the middle is just set.", 2700),
                ("Cool in the tin for 30 minutes before turning out.", 1800),
            ]),
    ];

    private static Sample Build(
        string title,
        string slug,
        string summary,
        bool tested,
        string difficulty,
        RecipeTimesViewModel times,
        int servings,
        string yieldText,
        IReadOnlyList<string> seasons,
        IReadOnlyList<string> cuisines,
        IReadOnlyList<string> courses,
        IReadOnlyList<string> lines,
        IReadOnlyList<(string Text, int? TimerSeconds)> steps,
        string? testerNotes = null) => new(
            title,
            slug,
            summary,
            tested,
            testerNotes,
            new CreateRecipeViewModel(
                title,
                slug,
                summary,
                IngredientGroups: [new RecipeIngredientGroupViewModel(
                    Lines: [.. lines.Select(text => new RecipeIngredientLineViewModel(Text: text))])],
                StepGroups: [new RecipeStepGroupViewModel(
                    Steps: [.. steps.Select(step => new RecipeStepViewModel(Text: step.Text, TimerSeconds: step.TimerSeconds))])],
                Times: times,
                Yield: new RecipeYieldViewModel(yieldText, servings),
                Difficulty: difficulty,
                Taxonomy: new RecipeTaxonomyViewModel(
                    Cuisines: [.. cuisines],
                    Courses: [.. courses],
                    Seasons: [.. seasons])));

    /// <summary>The taxonomy facets the samples name, for the seeder to say what it is waiting for.</summary>
    public static IReadOnlyList<string> Facets { get; } =
        [TaxonomyFacets.Cuisine, TaxonomyFacets.Course, TaxonomyFacets.Season];
}

/// <summary>
/// Whether a developer's machine fills an empty recipe library with <see cref="SampleRecipes"/> (RP.1.17).
/// </summary>
/// <remarks>
/// Off unless a host turns it on, and the Development <c>appsettings</c> is the only place that does. It writes
/// nothing when the library already holds a recipe, so it never surprises a database that has work in it.
/// </remarks>
public sealed class SampleRecipeOptions
{
    public const string SectionName = "Recipes:SampleData";

    public bool Enabled { get; set; }

    /// <summary>How long after the service starts the fill runs, so the taxonomy backfill is in before it.</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(10);
}
