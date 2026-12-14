using PantryCooks.Ai.Domain.Managers.Guardrails;
using PantryCooks.Ai.Domain.Managers.Output;

namespace PantryCooks.Ai.Tests.Guardrails;

/// <summary>
/// The guardrail that keeps an allergen warning visible on an adapted recipe (AI-09).
/// </summary>
/// <remarks>
/// Nothing calls it yet — adaptation is AI-03 (RP.7.3) and is its first caller — so these tests are what makes it a
/// guardrail that capability must use rather than a function somebody will have to rediscover.
/// </remarks>
public class AiSafetyWarningsTests
{
    private static readonly AiSafetyWarning Shellfish =
        new(AiWarningKind.SafetyCaution, "The stock is made with shellfish; check the carton.");

    private static readonly AiSafetyWarning Temperature =
        new(AiWarningKind.SafetyCaution, "Bring the custard to 72 °C and no further.");

    private static readonly AiSafetyWarning Culinary =
        new(AiWarningKind.CulinaryCaution, "Oat milk browns faster than dairy.");

    [Fact]
    public void A_safety_caution_the_answer_dropped_is_carried_forward_and_reported()
    {
        var (warnings, dropped) = AiSafetyWarnings.CarryForward([Shellfish], [Culinary]);

        // The failure this closes: a vegan adaptation that proposed a dairy swap and quietly dropped the shellfish
        // warning, because the change it made looked unrelated to it.
        Assert.Equal(Shellfish, Assert.Single(dropped));
        Assert.Contains(Shellfish, warnings);
        Assert.Contains(Culinary, warnings);
    }

    [Fact]
    public void An_answer_that_kept_every_caution_drops_nothing()
    {
        var (warnings, dropped) = AiSafetyWarnings.CarryForward([Shellfish], [Shellfish, Culinary]);

        Assert.Empty(dropped);
        Assert.Equal(2, warnings.Count);

        // Carried, not duplicated.
        Assert.Single(warnings, warning => warning == Shellfish);
    }

    [Fact]
    public void Only_safety_cautions_are_carried()
    {
        // A culinary caution about the source's own method may genuinely not apply to what was proposed; a safety
        // caution is not the model's to decide about.
        var (warnings, dropped) = AiSafetyWarnings.CarryForward([Culinary], []);

        Assert.Empty(dropped);
        Assert.Empty(warnings);
    }

    [Fact]
    public void Wording_is_compared_ignoring_case_and_surrounding_space()
    {
        var restated = new AiSafetyWarning(AiWarningKind.SafetyCaution, "  the stock is made with SHELLFISH; check the carton. ");

        var (_, dropped) = AiSafetyWarnings.CarryForward([Shellfish], [restated]);

        Assert.Empty(dropped);
    }

    [Fact]
    public void A_paraphrase_counts_as_dropped_so_the_capability_decides_rather_than_this_function()
    {
        var paraphrase = new AiSafetyWarning(AiWarningKind.SafetyCaution, "Watch out for shellfish in the stock.");

        var (_, dropped) = AiSafetyWarnings.CarryForward([Shellfish], [paraphrase]);

        // Judging whether two sentences mean the same thing is not a judgement about safety this code can make. It
        // reports the difference and the capability decides with the list in hand.
        Assert.Single(dropped);
    }

    [Fact]
    public void Several_dropped_cautions_are_all_reported()
    {
        var (warnings, dropped) = AiSafetyWarnings.CarryForward([Shellfish, Temperature], []);

        Assert.Equal(2, dropped.Count);
        Assert.Equal(2, warnings.Count);
    }

    [Fact]
    public void A_refusal_is_correctable_and_says_what_is_not_the_models_to_decide()
    {
        var refusal = AiSafetyWarnings.Refusal([Shellfish]);

        Assert.Equal(AiFailureCategory.SafetyBlocked, refusal.Category);
        Assert.Equal(AiOutputReason.SafetyWarningDropped, refusal.ReasonCode);
        Assert.True(refusal.IsCorrectableByReprompt);
        Assert.Contains("less caution than its source", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("not yours to decide", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refusing_with_nothing_dropped_is_a_programming_error() =>
        Assert.Throws<ArgumentException>(() => AiSafetyWarnings.Refusal([]));
}
