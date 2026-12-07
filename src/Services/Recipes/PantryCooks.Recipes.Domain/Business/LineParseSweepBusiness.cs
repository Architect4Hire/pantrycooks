using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Parsing;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// Parses again, without waiting for an editor's save, every line that is not settled (RP.1.8, PC-145): one written
/// before the parser existed, one waiting for a person — which a word Catalog has since added may now settle — and
/// one an older grammar parsed. A person's confirmation is never touched.
/// </summary>
internal interface ILineParseSweepBusiness
{
    /// <summary>One pass over every unsettled line, a batch at a time. How many lines' parses changed.</summary>
    Task<int> SweepAsync(CancellationToken cancellationToken);
}

internal sealed class LineParseSweepBusiness(IRecipeDataLayer recipes) : ILineParseSweepBusiness
{
    /// <summary>How many lines one batch reads and looks up together.</summary>
    internal const int BatchSize = 200;

    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        var changed = 0;
        Guid? after = null;

        while (true)
        {
            var lines = await recipes.ListLinesToParseAsync(after, BatchSize, cancellationToken).ConfigureAwait(false);
            if (lines.Count == 0)
            {
                return changed;
            }

            var readings = lines.ToDictionary(line => line.Id, line => IngredientLineGrammar.Read(line.Text));
            var hits = await recipes.FindIngredientWordsAsync(
                IngredientLineParser.FormsOf(readings.Values), cancellationToken).ConfigureAwait(false);

            foreach (var line in lines)
            {
                var parse = IngredientLineParser.Complete(readings[line.Id], hits);

                // The same reading is not written again, so a line waiting for a person keeps its place in the queue.
                if (line.Parse?.Parse is { } current && current.SameReadingAs(parse))
                {
                    continue;
                }

                if (await recipes.WriteSweptParseAsync(line.Id, line.Text, parse, cancellationToken).ConfigureAwait(false))
                {
                    changed++;
                }
            }

            after = lines[^1].Id;
        }
    }
}
