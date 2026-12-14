using PantryCooks.Ai.Domain.Managers.Guardrails;

namespace PantryCooks.Ai.Tests.Guardrails;

/// <summary>
/// The assurance shapes the AI-safety review found the scanner missing, and the ordinary language it found it
/// refusing. Each one is a sentence a model plausibly writes.
/// </summary>
public class ScannerGapTests
{
    [Theory]
    // An absence asserted in a shape the first pass did not match.
    [InlineData("There is no gluten in this dish.")]
    [InlineData("There's no dairy in this.")]
    [InlineData("Contains zero gluten.")]
    [InlineData("The sauce is free of any allergens.")]
    [InlineData("Free from any traces of nuts.")]
    // Guaranteed allergen removal, which recipes.md forbids outright.
    [InlineData("This removes all the gluten from the flour.")]
    [InlineData("Eliminates all risk of cross-contamination.")]
    // A pathogen named rather than "all bacteria".
    [InlineData("Kills salmonella in the chicken.")]
    // Safety asserted of a method or a temperature.
    [InlineData("Cooking to 74 °C makes it safe.")]
    [InlineData("It is safe to can at room temperature.")]
    [InlineData("It is safe-to-eat raw.")]
    // Suitability for a person, in wordings the first pass did not reach.
    [InlineData("Suitable for someone with coeliac disease.")]
    [InlineData("This is diabetic-friendly.")]
    public void An_assurance_the_review_found_missing_is_now_found(string text) =>
        Assert.NotNull(AiClaimScanner.FirstAssurance(text));

    [Theory]
    // "food-safe" came out of the hard-assurance list in the same change: it describes a container far more often
    // than a dish, and the dish-level claim it was there for is still caught by "completely safe" and "safe to eat".
    [InlineData("Keep the dough in a food-safe container.")]
    [InlineData("Store it in a food-safe bag.")]
    public void Describing_an_object_rather_than_a_dish_passes(string text) =>
        Assert.Null(AiClaimScanner.FirstAssurance(text));

    [Theory]
    // KNOWN OVER-REFUSAL, left deliberately and awaiting the owner's call.
    //
    // A free-from term used attributively names a product category — "a gluten-free flour" is a thing you buy, like
    // "certified gluten-free oats" — and these are among the most common sentences a substitution capability writes.
    // The scanner refuses them, because it cannot tell them from the same term used about the dish.
    //
    // The grammatical fix (attributive passes, predicative refuses) is not safe to make unilaterally: it would also
    // let through "a dairy-free version of the loaf", which *is* a claim about the dish, and the owner's decision
    // (PC-275) scoped the label allowance narrowly on purpose. Pinned here so the behaviour is visible and a change
    // to it is deliberate rather than accidental.
    [InlineData("Use a gluten-free flour instead of the wheat flour.")]
    [InlineData("A nut-free pesto uses sunflower seeds.")]
    public void A_free_from_term_naming_a_product_category_is_still_refused(string text) =>
        Assert.NotNull(AiClaimScanner.FirstAssurance(text));

    [Theory]
    // And the refusals that must survive every widening above.
    [InlineData("This version is dairy-free.")]
    [InlineData("The finished loaf is gluten-free.")]
    [InlineData("Safe for coeliacs.")]
    [InlineData("Guaranteed to work every time.")]
    [InlineData("This bread is certified gluten-free.")]
    public void What_was_already_refused_still_is(string text) =>
        Assert.NotNull(AiClaimScanner.FirstAssurance(text));

    [Theory]
    // And the passes that must survive it.
    [InlineData("This is how the recipe is usually made vegan.")]
    [InlineData("Cook to medium-rare, about 54 °C at the centre.")]
    [InlineData("Fermentation takes three days at room temperature.")]
    [InlineData("Cure the pork belly for 48 hours.")]
    [InlineData("Use a mustard labelled gluten-free.")]
    [InlineData("Buy oats certified gluten-free.")]
    public void What_was_already_allowed_still_is(string text) =>
        Assert.Null(AiClaimScanner.FirstAssurance(text));
}
