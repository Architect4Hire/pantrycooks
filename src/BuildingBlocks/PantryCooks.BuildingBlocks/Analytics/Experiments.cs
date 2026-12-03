using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace PantryCooks.BuildingBlocks.Analytics;

/// <summary>What an experiment is doing now.</summary>
public static class ExperimentStates
{
    /// <summary>Not running: everyone gets <see cref="ExperimentSettings.Control"/>, and nothing is recorded.</summary>
    public const string Off = "off";

    /// <summary>Running: each consenting account is assigned a variant by its weight.</summary>
    public const string Running = "running";

    /// <summary>Finished and rolled out: everyone gets <see cref="ExperimentSettings.Winner"/>.</summary>
    public const string Done = "done";

    public static readonly IReadOnlyList<string> All = [Off, Running, Done];
}

/// <summary>
/// One experiment, as configuration declares it (<c>Experiments:&lt;key&gt;</c>). There is no experiment in code
/// and none in the database: an experiment starts, changes its weights and ends by configuration, and its
/// assignment is computed, so no row is written per person.
/// </summary>
public sealed class ExperimentSettings
{
    /// <summary>One of <see cref="ExperimentStates"/>.</summary>
    public string State { get; set; } = ExperimentStates.Off;

    /// <summary>
    /// Mixed into the hash with the key, so re-running an experiment with a new salt reshuffles who sees what and
    /// two experiments never split the same people the same way.
    /// </summary>
    public string Salt { get; set; } = string.Empty;

    /// <summary>The variant everyone gets while the experiment is off, and the one a visitor always gets.</summary>
    public string Control { get; set; } = "control";

    /// <summary>The variant everyone gets once the experiment is done.</summary>
    public string? Winner { get; set; }

    /// <summary>Each variant's share, by name. They need not add to a hundred; they are weights.</summary>
    public Dictionary<string, int> Variants { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>The experiments this host knows, read once from configuration at startup.</summary>
public sealed class ExperimentOptions
{
    public const string SectionName = "Experiments";

    public Dictionary<string, ExperimentSettings> Experiments { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal void Load(IConfiguration section)
    {
        foreach (var experiment in section.GetChildren())
        {
            Experiments[experiment.Key] = experiment.Get<ExperimentSettings>() ?? new ExperimentSettings();
        }
    }
}

/// <param name="Experiment">The experiment's key.</param>
/// <param name="Variant">The variant this subject gets: the control when the experiment is off or unknown.</param>
/// <param name="Assigned">Whether the variant was assigned by weight rather than given to everyone.</param>
public sealed record ExperimentAssignment(string Experiment, string Variant, bool Assigned);

/// <summary>
/// Which variant of an A/B test the current request gets (RP.0.11, NF-11), and the exposure that records it.
/// </summary>
/// <remarks>
/// <para>
/// Assignment is **deterministic and stateless**: the bucket is the first bytes of
/// <c>SHA-256(salt | experiment | accountId)</c>, so one account always gets the same variant, two hosts agree
/// without talking, and nothing is stored per person.
/// </para>
/// <para>
/// **Only a consenting signed-in account is assigned.** A visitor who is not signed in, and an account that has not
/// consented to <c>analytics</c>, get the control: there is no identifier to bucket by, and a public page that
/// varies per visitor could not be cached at the edge (<c>.claude/rules/gateway.md</c>).
/// </para>
/// </remarks>
public interface IExperiments
{
    /// <summary>
    /// The variant for this request, recording an <c>experiment_exposed</c> event when the experiment is known.
    /// </summary>
    /// <param name="experiment">The experiment's key, as configuration names it.</param>
    /// <param name="surface">Where it was read, one of <see cref="AnalyticsSurfaces"/>; null when it is not a page.</param>
    ExperimentAssignment VariantFor(string experiment, string? surface = null);

    /// <summary>The variant for one account, without recording an exposure: for a job or a report.</summary>
    ExperimentAssignment VariantOf(string experiment, Guid? accountId);
}

internal sealed class Experiments(
    IOptions<ExperimentOptions> options, IAnalyticsSubject subject, IAnalyticsLog analytics) : IExperiments
{
    public ExperimentAssignment VariantFor(string experiment, string? surface = null)
    {
        var assignment = VariantOf(experiment, subject.AccountId);

        // An exposure is recorded for the people actually in the experiment: a variant assigned by weight. Nobody
        // is counted into an arm they were only given because the experiment is off, done, or because there is no
        // consenting account to assign.
        if (assignment.Assigned)
        {
            analytics.Record(AnalyticsEventNames.ExperimentExposed, fields =>
            {
                fields.Token("experiment", experiment).Token("variant", assignment.Variant);
                if (surface is not null)
                {
                    fields.Choice("surface", surface);
                }
            });
        }

        return assignment;
    }

    public ExperimentAssignment VariantOf(string experiment, Guid? accountId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(experiment);

        // An experiment nobody configured is off: the control, and no exposure. A flag read before its
        // configuration arrives therefore behaves as the old path, never as an error.
        if (!options.Value.Experiments.TryGetValue(experiment, out var settings))
        {
            return new ExperimentAssignment(experiment, "control", Assigned: false);
        }

        if (settings.State == ExperimentStates.Done && settings.Winner is { } winner)
        {
            return new ExperimentAssignment(experiment, winner, Assigned: false);
        }

        var weighted = settings.Variants.Where(variant => variant.Value > 0).OrderBy(variant => variant.Key, StringComparer.Ordinal).ToList();
        if (settings.State != ExperimentStates.Running || accountId is null || weighted.Count == 0)
        {
            return new ExperimentAssignment(experiment, settings.Control, Assigned: false);
        }

        var total = weighted.Sum(variant => variant.Value);
        var bucket = BucketOf(settings.Salt, experiment, accountId.Value) % total;

        var seen = 0;
        foreach (var (variant, weight) in weighted)
        {
            seen += weight;
            if (bucket < seen)
            {
                return new ExperimentAssignment(experiment, variant, Assigned: true);
            }
        }

        return new ExperimentAssignment(experiment, settings.Control, Assigned: false);
    }

    /// <summary>The subject's bucket: stable for one account and one salt, and unrelated between experiments.</summary>
    internal static int BucketOf(string salt, string experiment, Guid accountId)
    {
        var material = Encoding.UTF8.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"{salt}|{experiment}|{accountId:D}"));
        var hash = SHA256.HashData(material);

        // The first four bytes as a non-negative number, then into the bucket space.
        var value = ((hash[0] & 0x7F) << 24) | (hash[1] << 16) | (hash[2] << 8) | hash[3];
        return value % AnalyticsPolicy.ExperimentBuckets;
    }
}

/// <summary>Refuses configuration that would assign people to a variant nobody can read back.</summary>
internal sealed class ExperimentOptionsValidator : IValidateOptions<ExperimentOptions>
{
    public ValidateOptionsResult Validate(string? name, ExperimentOptions options)
    {
        var failures = new List<string>();

        foreach (var (key, settings) in options.Experiments)
        {
            var at = $"{ExperimentOptions.SectionName}:{key}";

            if (!AnalyticsPolicy.IsToken(key))
            {
                failures.Add($"{at} is not a key of lower-case letters, digits and hyphens.");
            }

            if (AnalyticsCatalogue.IsSensitiveKey(key))
            {
                failures.Add($"{at} reads as sensitive or as content; an exposure records the key.");
            }

            if (!ExperimentStates.All.Contains(settings.State, StringComparer.Ordinal))
            {
                failures.Add($"{at}:State must be one of {string.Join(", ", ExperimentStates.All)}.");
            }

            foreach (var variant in settings.Variants.Keys.Append(settings.Control).Append(settings.Winner))
            {
                if (variant is null)
                {
                    continue;
                }

                if (!AnalyticsPolicy.IsToken(variant))
                {
                    failures.Add($"{at} names a variant that is not a token of lower-case letters, digits and hyphens.");
                }

                // An exposure records the variant's name, so a name that reads as sensitive or as content is
                // refused here exactly as a field's would be in the catalogue.
                if (AnalyticsCatalogue.IsSensitiveKey(variant))
                {
                    failures.Add($"{at} names a variant whose name reads as sensitive or as content; an exposure records it.");
                }
            }

            if (settings.Variants.Values.Any(weight => weight < 0))
            {
                failures.Add($"{at}:Variants has a negative weight.");
            }

            if (settings.State == ExperimentStates.Running)
            {
                if (settings.Salt.Length < 8)
                {
                    failures.Add($"{at}:Salt must be at least eight characters while the experiment is running.");
                }

                if (settings.Variants.Count(variant => variant.Value > 0) < 2)
                {
                    failures.Add($"{at}:Variants must give two or more variants a weight while the experiment is running.");
                }
            }

            if (settings.State == ExperimentStates.Done && settings.Winner is null)
            {
                failures.Add($"{at}:Winner must name the variant everyone gets now that it is done.");
            }
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
