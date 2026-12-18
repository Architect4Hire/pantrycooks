using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Editorial.Contracts;

/// <summary>
/// What the test kitchen now says about one recipe (ED-01, RP.4.2): written to Editorial's outbox in the same
/// transaction as the test itself, and consumed by <b>Recipes</b>, which owns the recipe and its mark.
/// </summary>
/// <remarks>
/// <para>
/// <b>One event for both answers.</b> <paramref name="TestedAt"/> null is a verdict withdrawn — the badge comes off
/// and the notes go with it — and a second event type would ask every consumer to learn two shapes for one fact.
/// </para>
/// <para>
/// <b>It says what the kitchen found, not what Recipes should do.</b> Whether the recipe exists, whether it is one
/// the kitchen tests at all and what its own mark then becomes are Recipes' to decide: a service never changes
/// another's state because a message told it to (<c>.claude/rules/services.md</c>, "Communication"). Editorial
/// checks the same things when the test is recorded, so a tester is refused to their face rather than silently, but
/// the check that counts is the owner's.
/// </para>
/// <para>
/// <paramref name="Revision"/> rises with every message about the same recipe, so a consumer applies one only when
/// it is newer than what it holds, in whatever order deliveries arrive (<c>.claude/rules/messaging.md</c>,
/// "Consuming"). A withdrawal and a fresh test arriving out of order would otherwise leave a badge up that the
/// kitchen has taken down.
/// </para>
/// </remarks>
/// <param name="RecipeId">The recipe the kitchen tested, as Recipes names it.</param>
/// <param name="Revision">This message's place in that recipe's sequence of verdicts; higher is newer.</param>
/// <param name="TestedAt">
/// When the kitchen first marked it tested, or null when the verdict has been withdrawn. Set once and not moved by a
/// later edit to the notes: it is when the recipe became tested, and rewriting a sentence does not unsay that.
/// </param>
/// <param name="Notes">
/// What the kitchen found, in the tester's own words, or null. Untrusted text wherever it is shown, and never a
/// claim about safety, suitability or an allergen — a note is cooking advice (<c>.claude/rules/recipes.md</c>).
/// </param>
[IntegrationEvent("Editorial.RecipeTested", 1)]
public sealed record RecipeTestedV1(
    Guid RecipeId, long Revision, DateTimeOffset? TestedAt, string? Notes) : IIntegrationEvent;
