using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;

namespace PantryCooks.Recipes.Domain.Managers.DataRights;

/// <summary>
/// Every table in the <c>recipes</c> schema, with what an account's deletion does to it (RP.0.8).
/// </summary>
/// <remarks>
/// <para>
/// Two zones of this schema hold account data. The recipe box (RP.1.19, BR-03) is one account's own outright — the
/// recipes it saved, the shelves it put them on and the private note on each — so both its tables are deleted with
/// the account, as an <c>IAccountOwned</c> table must be.
/// </para>
/// <para>
/// The other is the projection of the pictures an account uploaded
/// (<see cref="Pictures.RecipePicture"/>). Those rows carry the uploader's own description of the photograph and
/// the credit they asked for, and a recipe page serves both, so a deletion that left them would keep crediting a
/// photographer who asked to be forgotten. Recipes therefore joins PC-53's choreography (PC-101): it erases the
/// rows, takes the pictures off the recipes that showed them, and publishes <c>Recipes.AccountDataErased</c>.
/// </para>
/// <para>
/// A recipe names its author (RP.1.7, RC-10), so <c>Recipes</c> is account data too, and a deletion
/// <em>anonymizes</em> it: the recipe stays, published or not, and its author is cleared, so it shows no byline
/// (PC-137). A recipe's words are the recipe's, and editorial recipes must not vanish when a staff editor leaves;
/// whose they were is the person's. <b>With one exception, settled by RP.3.5 as CM-01's to settle (PC-308):</b> a
/// community recipe that was <em>never</em> published goes with the account outright. A draft and a submission are
/// account-owned until moderation publishes them (<c>.claude/rules/tenancy.md</c>, "Data zones"), and a draft whose
/// author is gone is a recipe nobody can read, send or publish. One that was once public stays and loses its byline,
/// as every published recipe does: the page and moderation's record of it outlive the person.
/// </para>
/// <para>
/// Nothing is exported, and that is PC-53's open question rather than a decision taken here, exactly as Media
/// recorded it: how a second service's part reaches Identity's archive is decided by the prompt that joins the
/// export. Deletion does not wait for that answer.
/// </para>
/// </remarks>
public static class RecipesAccountData
{
    private const string ExportPending =
        "The export's open question (PC-53): how a second service's part reaches Identity's archive is decided by "
        + "the prompt that joins the export. Deletion does not wait for it.";

    public static IReadOnlyList<AccountDataTable> Tables { get; } =
    [
        new("Recipes", AccountErasure.Anonymize,
            "Published content with an author key (RP.1.7, RC-10): a title, a slug, a summary, its times, yield, "
            + "difficulty, source and test-kitchen date, the ids of the pictures it shows, and the account that "
            + "wrote it. The author's deletion clears AuthorAccountId and leaves the recipe, so it shows no byline "
            + "(PC-137); a picture of the deleted account is taken off it as well (PC-101). A community recipe that "
            + "was never published is the exception and is deleted outright: a draft and a submission are the "
            + "account's own until moderation publishes them (RP.3.5, PC-308).")
        {
            NotExportedBecause = ExportPending,
        },
        new("RecipeSlugs", AccountErasure.NotAccountData,
            "Every slug a recipe has had, so an old link still leads to it. Part of the recipe, not of a person."),
        new("RecipeGalleryItems", AccountErasure.NotAccountData,
            "Which Media assets a recipe shows, and in what order. Ids and positions only; a row naming an erased "
            + "account's picture is deleted with that picture."),
        new("RecipeIngredientGroups", AccountErasure.NotAccountData,
            "The named parts a recipe's ingredients are divided into, and their order. A heading an editor typed "
            + "about the recipe, not about a person."),
        new("RecipeStepGroups", AccountErasure.NotAccountData,
            "The named parts a recipe's method is divided into, and their order. Part of the recipe, as above."),
        new("RecipeIngredientLines", AccountErasure.NotAccountData,
            "One ingredient of a recipe, as its author typed it, its place in its group, and its parse (RP.1.8): "
            + "an amount, a unit, a catalogue ingredient's id and how sure the parser was. Published content about "
            + "the recipe; the recipe's author is on Recipes, and nothing here records who confirmed a parse."),
        new("RecipeSteps", AccountErasure.NotAccountData,
            "One step of a recipe's method: its words, its place, its timer and the id of the photograph it shows. "
            + "Published content, as the recipe is. A deletion does edit these rows — a photograph of the deleted "
            + "account is taken off the step that showed it (PC-119) — but that is the picture's erasure reaching "
            + "the step, not the step being an account's."),
        new("RecipeStepIngredientLines", AccountErasure.NotAccountData,
            "Which ingredient lines a step uses, and in what order. Two ids and a position; nothing of a person."),
        new("RecipeTaxonomyTerms", AccountErasure.NotAccountData,
            "Which managed taxonomy terms a recipe is described by, and in what order (RP.1.6). Two ids and a "
            + "position; part of the recipe, not of a person."),
        new("TaxonomyTerms", AccountErasure.NotAccountData,
            "The projection of Catalog's managed taxonomy terms (RP.1.6): platform reference data, nobody's own."),
        new("TaxonomyTermNames", AccountErasure.NotAccountData,
            "A projected taxonomy term's words in one locale: platform reference data, as the term is."),
        new("Ingredients", AccountErasure.NotAccountData,
            "The projection of Catalog's canonical ingredients (RP.1.8): platform reference data, nobody's own."),
        new("IngredientNames", AccountErasure.NotAccountData,
            "A projected ingredient's name in one locale: platform reference data, as the ingredient is."),
        new("IngredientWords", AccountErasure.NotAccountData,
            "The words that mean a projected ingredient, in their matching form: platform reference data."),
        new("IngredientAllergens", AccountErasure.NotAccountData,
            "A projected ingredient's answer about one allergen (RP.1.9): a fact about a food, nobody's own."),
        new("IngredientDiets", AccountErasure.NotAccountData,
            "A projected ingredient's answer about one diet (RP.1.9): a fact about a food, nobody's own."),
        new("RecipeTagOverrides", AccountErasure.Anonymize,
            "A moderator's override of one of a recipe's diet or allergen tags (RP.1.9): the state, the reason, when, "
            + "and the moderator's account. The override is the recipe's and stays; the deletion clears who set it.")
        {
            NotExportedBecause = ExportPending,
        },
        new("RecipeTagRefreshes", AccountErasure.NotAccountData,
            "An ingredient whose Catalog allergen or diet answers changed, waiting for its published recipes to say "
            + "their tags again (RP.1.16): an ingredient id and a place in the sweep, nobody's own."),
        new("RecipeBoxSaves", AccountErasure.Delete,
            "One recipe an account has saved (RP.1.19, BR-03): the recipe's id, the folder it is shelved on, the "
            + "title it was saved under, the private note on it, and when. The account's own, and nobody else's to "
            + "read, so it goes with the account.")
        {
            NotExportedBecause = ExportPending,
        },
        new("RecipeBoxFolders", AccountErasure.Delete,
            "One shelf of an account's recipe box: a name it chose, and when. Its own, so it goes with it.")
        {
            NotExportedBecause = ExportPending,
        },
        new("RecipeSubmissions", AccountErasure.Delete,
            "Every time this account sent one of its recipes for moderation (RP.3.5, CM-01): the recipe's id, the "
            + "version it was sent at, and when. The account's own record of its own sending, so it goes with the "
            + "account; what remains of a submission is the queue's record in Community, which keeps the decision "
            + "and clears the actor.")
        {
            NotExportedBecause = ExportPending,
        },
        new("RecipeAiRequests", AccountErasure.Delete,
            "Every time this account asked for one of its drafts to be read over by a model (RP.3.6, AI-04): the "
            + "recipe's id, which kind of help, and when. The account's own record of its own asking, which is what "
            + "its own daily limit is counted from, so it goes with the account.")
        {
            NotExportedBecause = ExportPending,
        },
        new("RecipeAiProposals", AccountErasure.NotAccountData,
            "What a model proposed about one draft (RP.3.6): the kind, the state, the task asked for, and which "
            + "model and prompt version answered. It hangs off the recipe and names nobody — a community recipe that "
            + "was never published takes it with it (PC-308), and one that was once public keeps its page and these "
            + "rows, as it keeps its lines."),
        new("RecipeAiTagProposals", AccountErasure.NotAccountData,
            "Which taxonomy terms a model proposed for a draft, and in what order. Two ids and a position; part of "
            + "the proposal, not of a person."),
        new("RecipeAiLineProposals", AccountErasure.NotAccountData,
            "Which canonical ingredient a model says one unread line names. Ids and a catalogue key; nothing of a "
            + "person, and nothing of the recipe beyond the line it points at."),
        new("RecipeAiNutritionLines", AccountErasure.NotAccountData,
            "What a model estimated one ingredient line contributes, or that it could not read it (RP.3.6). Four "
            + "figures and a flag about a line of a recipe; nothing about anybody, and no health or medical claim."),
        new("RecipePictures", AccountErasure.Delete,
            "The projection of every picture the account uploaded: its size, the uploader's own description and "
            + "the credit they asked for. A recipe page serves all three, so they go with the account.")
        {
            NotExportedBecause = ExportPending,
        },
        new("RecipePictureRenditions", AccountErasure.Delete,
            "The widths and formats Media rendered of those pictures. Deleted with the picture they belong to.")
        {
            NotExportedBecause = ExportPending,
        },
        new("RecipeAccountErasures", AccountErasure.Retain,
            "The tombstone: the opaque account id and when its pictures went, nothing personal and nothing about "
            + "the pictures. Kept because it is what refuses a picture already in flight when the erasure ran, and "
            + "because it shows the erasure was done (PC-101).")
        {
            NotExportedBecause = "Written as the account's pictures are erased; there is no account left to export it to.",
        },
        .. AdminAuditDataErasure.Tables,
        .. TransportDataErasure.Tables,
        .. AnalyticsDataErasure.Tables,
    ];
}
