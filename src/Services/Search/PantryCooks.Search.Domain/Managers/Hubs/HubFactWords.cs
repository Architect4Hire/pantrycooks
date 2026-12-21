using System.Globalization;

namespace PantryCooks.Search.Domain.Managers.Hubs;

/// <summary>
/// A hub's words composed from its own library (RP.1.18, PC-214): the floor under the copy Catalog's editors write
/// (PC-389), for a term nobody has written copy for yet — one an editor adds and has not described, or one Catalog
/// gains in a deploy.
/// </summary>
/// <remarks>
/// <para>
/// Every sentence here is built from figures the server has just counted, so a composed hub still says something
/// true and particular about itself rather than repeating its own heading. It is formulaic where written copy is
/// not, which is why written copy wins wherever it exists and a guard test holds every starter term to having some.
/// </para>
/// <para>
/// Nothing is claimed that the figures do not say. A recipe whose author entered no times counts as neither quick
/// nor slow (PC-122), and the words never turn a count into advice.
/// </para>
/// </remarks>
public static class HubFactWords
{
    /// <summary>The words for a hub with no written copy, from its kind, its name and its figures.</summary>
    public static HubWords Compose(string kind, string name, HubFactsServiceModel facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var noun = Noun(kind);

        if (facts.Recipes == 0)
        {
            return new HubWords(
                $"No {name} recipes have been published yet.",
                [
                    $"{name} is a {noun} our editors tag recipes with, and nothing in the library carries it so far. " +
                    $"The first {name} recipe to be published will appear here.",
                ]);
        }

        var sentences = new List<string>
        {
            $"{Figure(facts.Recipes, "published recipe", "published recipes")} in the PantryCooks library " +
            $"{(facts.Recipes == 1 ? "carries" : "carry")} the {noun} {name}, the most-read of them first.",
        };

        if (facts.Tested > 0)
        {
            sentences.Add(
                $"{Figure(facts.Tested, "of them has", "of them have")} been through our test kitchen.");
        }

        if (facts.Quick > 0)
        {
            sentences.Add(
                $"{Figure(facts.Quick, "of them is", "of them are")} on the table in " +
                $"{facts.QuickMinutes.ToString(CultureInfo.InvariantCulture)} minutes or less, by the times their " +
                "authors entered.");
        }

        return new HubWords(
            $"{Figure(facts.Recipes, "recipe", "recipes")} tagged {name}, the most-read first.",
            [string.Join(' ', sentences)]);
    }

    /// <summary>What one of a kind's terms is called in a sentence.</summary>
    private static string Noun(string kind) => kind switch
    {
        HubKinds.Cuisines => "cuisine",
        HubKinds.Ingredients => "main ingredient",
        _ => "occasion",
    };

    /// <summary>A figure and what it counts, so no sentence carries a bare number.</summary>
    private static string Figure(int count, string singular, string plural) =>
        $"{count.ToString("N0", CultureInfo.InvariantCulture)} {(count == 1 ? singular : plural)}";
}
