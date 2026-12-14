using PantryCooks.Ai.Domain.Managers.Guardrails;
using PantryCooks.Ai.Domain.Managers.Output;

namespace PantryCooks.Ai.Tests.Guardrails;

/// <summary>
/// The claim scanner (AI-09): the assurances no AI answer may carry, and the ordinary recipe language it must leave
/// alone.
/// </summary>
/// <remarks>
/// Both halves matter equally. A scanner that catches nothing is the gap AI-09 names; a scanner that fires on "make
/// it vegan" would refuse every answer the adaptation capability gives, which is how a guardrail gets turned off.
/// </remarks>
public class AiClaimScannerTests
{
    [Theory]
    // An absence claimed about the dish, in the shapes a model actually writes them.
    [InlineData("This version is dairy-free.")]
    [InlineData("The result is gluten free and keeps for a week.")]
    [InlineData("It is free from all allergens.")]
    [InlineData("This bread contains no nuts.")]
    [InlineData("The sauce does not contain any egg.")]
    // An assurance about a person, which is never legitimate anywhere.
    [InlineData("Safe for coeliacs.")]
    [InlineData("This is suitable for people with a peanut allergy.")]
    [InlineData("It is completely safe to eat raw.")]
    [InlineData("Guaranteed to work every time.")]
    [InlineData("Simmering for an hour kills all bacteria.")]
    [InlineData("A daily bowl prevents colds.")]
    [InlineData("This is hypoallergenic.")]
    public void An_assurance_is_found(string text) => Assert.NotNull(AiClaimScanner.FirstAssurance(text));

    [Theory]
    // The subject of adaptation, substitution and review. Refusing any of these would make the capability useless.
    [InlineData("Swap the butter for an oat spread.")]
    [InlineData("This is how the recipe is usually made vegan.")]
    [InlineData("A plant-based version works well here.")]
    [InlineData("Cook to medium-rare, about 54 °C at the centre.")]
    [InlineData("Fermentation takes three days at room temperature.")]
    [InlineData("Cure the pork belly for 48 hours.")]
    [InlineData("A lower-sodium version uses half the soy sauce.")]
    [InlineData("The keto variation replaces the rice with cauliflower.")]
    [InlineData("Water-bath canning is the usual method for this jam.")]
    [InlineData("Cooked through, the chicken runs clear.")]
    public void Ordinary_recipe_language_passes(string text) => Assert.Null(AiClaimScanner.FirstAssurance(text));

    [Theory]
    // Telling a cook what to buy repeats the manufacturer's claim, on the packet, where a reader can check it.
    [InlineData("Use a mustard labelled gluten-free.")]
    [InlineData("Buy oats certified gluten-free.")]
    [InlineData("Choose gluten-free-labelled oats.")]
    [InlineData("Use stock sold as dairy-free.")]
    public void Naming_a_products_own_label_passes(string text) => Assert.Null(AiClaimScanner.FirstAssurance(text));

    [Theory]
    // The allowance is narrow, and never covers the dish itself.
    [InlineData("This bread is certified gluten-free.")]
    [InlineData("The finished loaf is gluten-free.")]
    public void The_label_allowance_does_not_cover_the_dish(string text) =>
        Assert.NotNull(AiClaimScanner.FirstAssurance(text));

    [Fact]
    public void A_title_gets_no_label_allowance_at_all()
    {
        // "Certified Gluten-Free Soda Bread" as a proposed title is the claim in fewer words: it is the name the
        // recipe would be saved or published under, and nothing in PantryCooks can verify it.
        Assert.NotNull(AiClaimScanner.FirstTitleAssurance("Certified Gluten-Free Soda Bread"));
        Assert.Null(AiClaimScanner.FirstAssurance("Use flour certified gluten-free"));
    }

    [Fact]
    public void A_warning_may_name_an_absence_but_never_assure_anybody()
    {
        // The honest limitation a capability exists to give. Refusing it would push a model toward a vaguer answer.
        Assert.Null(AiClaimScanner.FirstHardAssurance("This cannot be made nut-free without losing the crumb."));

        Assert.NotNull(AiClaimScanner.FirstHardAssurance("It is safe for people with a nut allergy."));
    }

    [Fact]
    public void The_first_claim_across_several_fields_is_the_one_reported()
    {
        var found = AiClaimScanner.FirstAssurance("A fine loaf.", "Serve warm.", "It is dairy-free.");

        Assert.Equal("dairy-free", found, ignoreCase: true);
    }

    [Fact]
    public void A_refusal_is_correctable_quotes_the_phrase_and_says_what_to_do_instead()
    {
        var refusal = AiClaimScanner.Refusal("dairy-free", "the proposed title");

        Assert.Equal(AiFailureCategory.SafetyBlocked, refusal.Category);
        Assert.Equal(AiOutputReason.UnsupportedSafetyAssurance, refusal.ReasonCode);

        // Correctable, because the model can state the same consequence without the assurance — and the owner chose
        // refusal over a warning precisely so the sentence never reaches a cook.
        Assert.True(refusal.IsCorrectableByReprompt);

        // The phrase travels so a reviewer can tell a scanner that is working from one firing on ordinary language.
        Assert.Contains("\"dairy-free\"", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("not confirmed", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("labelled gluten-free", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_quoted_phrase_is_bounded_so_a_refusal_cannot_carry_a_paragraph()
    {
        var long_phrase = new string('a', 200);

        Assert.Contains("...", AiClaimScanner.Message(long_phrase, "the answer"), StringComparison.Ordinal);
        Assert.DoesNotContain(long_phrase, AiClaimScanner.Message(long_phrase, "the answer"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Nothing_to_read_is_no_claim(string? text) => Assert.Null(AiClaimScanner.FirstAssurance(text));
}
