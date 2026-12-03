using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Testing;

namespace PantryCooks.BuildingBlocks.Tests.Analytics;

/// <summary>
/// The A/B flags (RP.0.11, NF-11): assignment is computed, stable and only for a consenting signed-in account, and
/// an exposure is recorded for the people actually in the experiment.
/// </summary>
public class ExperimentTests
{
    private const string Key = "recipe-hero";

    private readonly AnalyticsCapture analytics = new();

    private IExperiments Flags(Guid? accountId, params (string Key, ExperimentSettings Settings)[] experiments)
    {
        var options = new ExperimentOptions();
        foreach (var (key, settings) in experiments)
        {
            options.Experiments[key] = settings;
        }

        return new Experiments(Options.Create(options), new FixedSubject(accountId), analytics);
    }

    private static ExperimentSettings Running(int control = 50, int hero = 50) => new()
    {
        State = ExperimentStates.Running,
        Salt = "rp-0-11-hero",
        Variants = new Dictionary<string, int>(StringComparer.Ordinal) { ["control"] = control, ["hero"] = hero },
    };

    [Fact]
    public void An_experiment_nobody_configured_is_the_control_and_is_not_recorded()
    {
        var assignment = Flags(Guid.NewGuid()).VariantFor(Key);

        Assert.Equal(new ExperimentAssignment(Key, "control", Assigned: false), assignment);
        Assert.Empty(analytics.Recorded);
    }

    [Fact]
    public void An_experiment_that_is_off_is_the_control_and_is_not_recorded()
    {
        var assignment = Flags(Guid.NewGuid(), (Key, new ExperimentSettings { State = ExperimentStates.Off })).VariantFor(Key);

        Assert.Equal("control", assignment.Variant);
        Assert.False(assignment.Assigned);
        Assert.Empty(analytics.Recorded);
    }

    [Fact]
    public void A_finished_experiment_gives_everyone_the_winner()
    {
        var settings = Running();
        settings.State = ExperimentStates.Done;
        settings.Winner = "hero";

        var assignment = Flags(accountId: null, (Key, settings)).VariantFor(Key);

        Assert.Equal("hero", assignment.Variant);
        Assert.False(assignment.Assigned);
        Assert.Empty(analytics.Recorded);
    }

    /// <summary>
    /// Only a consenting signed-in account is assigned: there is no identifier to bucket a visitor by, and a public
    /// page that varied per visitor could not be cached at the edge.
    /// </summary>
    [Fact]
    public void Without_a_subject_the_control_is_given_and_nothing_is_recorded()
    {
        var assignment = Flags(accountId: null, (Key, Running())).VariantFor(Key, AnalyticsSurfaces.RecipePage);

        Assert.Equal("control", assignment.Variant);
        Assert.False(assignment.Assigned);
        Assert.Empty(analytics.Recorded);
    }

    [Fact]
    public void A_consenting_account_is_assigned_the_same_variant_every_time_and_its_exposure_is_recorded()
    {
        var account = Guid.NewGuid();
        var flags = Flags(account, (Key, Running()));

        var first = flags.VariantFor(Key, AnalyticsSurfaces.RecipePage);
        var again = flags.VariantFor(Key, AnalyticsSurfaces.RecipePage);

        Assert.True(first.Assigned);
        Assert.Contains(first.Variant, (string[])["control", "hero"]);
        Assert.Equal(first.Variant, again.Variant);

        Assert.Equal(2, analytics.Recorded.Count);
        Assert.Equal(
            $$"""{"experiment":"{{Key}}","variant":"{{first.Variant}}","surface":"recipe-page"}""",
            analytics.Recorded[0].Fields);
    }

    [Fact]
    public void A_variant_read_for_a_report_records_no_exposure()
    {
        var flags = Flags(Guid.NewGuid(), (Key, Running()));
        var account = Guid.NewGuid();

        Assert.Equal(flags.VariantOf(Key, account).Variant, flags.VariantOf(Key, account).Variant);
        Assert.Empty(analytics.Recorded);
    }

    [Fact]
    public void The_weights_spread_accounts_across_the_variants()
    {
        var flags = Flags(Guid.NewGuid(), (Key, Running(control: 80, hero: 20)));
        var accounts = Enumerable.Range(0, 4_000).Select(_ => Guid.NewGuid()).ToList();

        var hero = accounts.Count(account => flags.VariantOf(Key, account).Variant == "hero");

        // Four thousand accounts at a fifth: comfortably inside chance for a hash that spreads at all.
        Assert.InRange(hero / (double)accounts.Count, 0.17, 0.23);
    }

    [Fact]
    public void One_account_is_bucketed_differently_by_each_salt_and_each_experiment()
    {
        var account = Guid.NewGuid();
        var first = Experiments.BucketOf("salt-one", Key, account);

        Assert.NotEqual(first, Experiments.BucketOf("salt-two", Key, account));
        Assert.NotEqual(first, Experiments.BucketOf("salt-one", "other-test", account));
        Assert.Equal(first, Experiments.BucketOf("salt-one", Key, account));
        Assert.InRange(first, 0, AnalyticsPolicy.ExperimentBuckets - 1);
    }

    [Theory]
    [MemberData(nameof(RefusedConfigurations))]
    public void Configuration_that_could_not_be_read_back_is_refused(string why, string key, ExperimentSettings settings)
    {
        var options = new ExperimentOptions();
        options.Experiments[key] = settings;

        var result = new ExperimentOptionsValidator().Validate(null, options);

        Assert.True(result.Failed, why);
    }

    public static TheoryData<string, string, ExperimentSettings> RefusedConfigurations()
    {
        var oneVariant = Running();
        oneVariant.Variants["hero"] = 0;

        var shortSalt = Running();
        shortSalt.Salt = "short";

        var noWinner = Running();
        noWinner.State = ExperimentStates.Done;

        var badVariant = Running();
        badVariant.Variants["Hero Banner"] = 50;

        return new TheoryData<string, string, ExperimentSettings>
        {
            { "a running experiment with one arm measures nothing", Key, oneVariant },
            { "a short salt is guessable", Key, shortSalt },
            { "a finished experiment must say what everyone gets", Key, noWinner },
            { "a variant that is not a token cannot be recorded", Key, badVariant },
            { "a key that is not a token cannot be recorded", "Recipe Hero", Running() },
            { "an unknown state would be read as off", Key, new ExperimentSettings { State = "paused" } },
        };
    }

    private sealed class FixedSubject(Guid? accountId) : IAnalyticsSubject
    {
        public Guid? AccountId => accountId;
    }
}
