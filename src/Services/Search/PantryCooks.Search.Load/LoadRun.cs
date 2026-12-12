using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace PantryCooks.Search.Load;

/// <summary>What one request answered: whether it succeeded, how many recipes it returned, and a time it reported itself.</summary>
/// <param name="Ok">A success status, read to the end.</param>
/// <param name="Hits">How many results the page held.</param>
/// <param name="ReportedMs">A time the answer reports (the engine's own processing time), or null to use the measured one.</param>
internal readonly record struct Answer(bool Ok, int Hits, double? ReportedMs = null);

/// <summary>One request's outcome, timed from when it was due to be sent (PC-185).</summary>
internal readonly record struct Sample(string Kind, double Milliseconds, bool Ok, int Hits, double LagMs);

/// <summary>The figures of one stage: nearest-rank percentiles of what was measured, and what the answers held.</summary>
internal sealed record StageResult(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("ratePerSecond")] double RatePerSecond,
    [property: JsonPropertyName("seconds")] double Seconds,
    [property: JsonPropertyName("expected")] int Expected,
    [property: JsonPropertyName("requests")] int Requests,
    [property: JsonPropertyName("errors")] int Errors,
    [property: JsonPropertyName("p50")] double P50,
    [property: JsonPropertyName("p95")] double P95,
    [property: JsonPropertyName("p99")] double P99,
    [property: JsonPropertyName("max")] double Max,
    [property: JsonPropertyName("p95AllAttempts")] double P95AllAttempts,
    [property: JsonPropertyName("emptyWhereResultsExpected")] int EmptyWhereResultsExpected,
    [property: JsonPropertyName("resultsWhereNoneExpected")] int ResultsWhereNoneExpected,
    [property: JsonPropertyName("maxSendLagMs")] double MaxSendLagMs,
    [property: JsonPropertyName("byKind")] IReadOnlyDictionary<string, KindResult> ByKind)
{
    /// <summary>The one kind of search expected to find nothing.</summary>
    public const string NoMatch = "no-match";

    public double ErrorRate => Requests == 0 ? 1 : (double)Errors / Requests;

    /// <summary>Of the successful searches that should have found recipes, the share that found none.</summary>
    public double EmptyRate
    {
        get
        {
            var expectingResults = ByKind.Where(kind => kind.Key != NoMatch).Sum(kind => kind.Value.Requests);
            return expectingResults == 0 ? 1 : (double)EmptyWhereResultsExpected / expectingResults;
        }
    }

    public static StageResult From(string name, double rate, double seconds, int expected, IReadOnlyCollection<Sample> samples)
    {
        var ok = samples.Where(sample => sample.Ok).Select(sample => sample.Milliseconds).Order().ToArray();
        var all = samples.Select(sample => sample.Milliseconds).Order().ToArray();
        return new StageResult(
            name,
            rate,
            seconds,
            expected,
            samples.Count,
            samples.Count(sample => !sample.Ok),
            Percentile(ok, 50),
            Percentile(ok, 95),
            Percentile(ok, 99),
            ok.Length == 0 ? 0 : ok[^1],
            Percentile(all, 95),
            samples.Count(sample => sample.Ok && sample.Kind != NoMatch && sample.Hits == 0),
            samples.Count(sample => sample.Ok && sample.Kind == NoMatch && sample.Hits > 0),
            samples.Count == 0 ? 0 : samples.Max(sample => sample.LagMs),
            samples.GroupBy(sample => sample.Kind).OrderBy(group => group.Key, StringComparer.Ordinal).ToDictionary(
                group => group.Key,
                group =>
                {
                    var times = group.Where(sample => sample.Ok).Select(sample => sample.Milliseconds).Order().ToArray();
                    return new KindResult(group.Count(), group.Count(sample => sample.Ok && sample.Hits == 0), Percentile(times, 50), Percentile(times, 95));
                }));
    }

    /// <summary>The nearest-rank percentile: the smallest measurement at least <paramref name="percent"/>% are at or under.</summary>
    public static double Percentile(double[] sorted, double percent) =>
        sorted.Length == 0 ? 0 : sorted[Math.Clamp((int)Math.Ceiling(percent / 100 * sorted.Length) - 1, 0, sorted.Length - 1)];
}

internal sealed record KindResult(
    [property: JsonPropertyName("requests")] int Requests,
    [property: JsonPropertyName("empty")] int Empty,
    [property: JsonPropertyName("p50")] double P50,
    [property: JsonPropertyName("p95")] double P95);

/// <summary>
/// Sends requests at a fixed rate for a fixed time (RP.1.14, PC-185): an open model, so a request is due on its schedule
/// whether or not the ones before it have answered. Each query is drawn on the scheduling loop, in order, so a stage's
/// sequence is fixed by its seed; and each is timed from when it was <b>due</b>, so a sender that falls behind shows as
/// latency rather than hiding it (no coordinated omission). How far behind the sender ever fell is reported too.
/// </summary>
internal static class LoadRun
{
    public static async Task<StageResult> StageAsync<T>(
        string name,
        double rate,
        TimeSpan duration,
        Func<T> draw,
        Func<T, string> kindOf,
        Func<T, CancellationToken, Task<Answer>> send,
        CancellationToken cancellationToken)
    {
        var total = (int)Math.Round(rate * duration.TotalSeconds);
        var interval = TimeSpan.FromSeconds(1 / rate);
        var samples = new ConcurrentBag<Sample>();
        var inFlight = new List<Task>(total);
        var started = Stopwatch.GetTimestamp();

        for (var number = 0; number < total; number++)
        {
            var due = interval * number;
            var wait = due - Stopwatch.GetElapsedTime(started);
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, cancellationToken);
            }

            var query = draw();
            inFlight.Add(Task.Run(
                async () =>
                {
                    var lag = (Stopwatch.GetElapsedTime(started) - due).TotalMilliseconds;
                    Answer answer;
                    try
                    {
                        answer = await send(query, cancellationToken);
                    }
#pragma warning disable CA1031 // A failed request is a measurement, never a reason to stop the run.
                    catch (Exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
                    {
                        answer = new Answer(false, 0);
                    }

                    var latency = answer.ReportedMs ?? (Stopwatch.GetElapsedTime(started) - due).TotalMilliseconds;
                    samples.Add(new Sample(kindOf(query), latency, answer.Ok, answer.Hits, Math.Max(lag, 0)));
                },
                cancellationToken));
        }

        await Task.WhenAll(inFlight);
        return StageResult.From(name, rate, duration.TotalSeconds, total, samples);
    }
}

/// <summary>What a run found, and whether the budget held (PC-184, PC-185).</summary>
internal sealed record LoadReport(
    [property: JsonPropertyName("corpusVersion")] int CorpusVersion,
    [property: JsonPropertyName("recipes")] int Recipes,
    [property: JsonPropertyName("seed")] int Seed,
    [property: JsonPropertyName("isBudgetRun")] bool IsBudgetRun,
    [property: JsonPropertyName("indexingSeconds")] double IndexingSeconds,
    [property: JsonPropertyName("budgetMs")] double BudgetMs,
    [property: JsonPropertyName("gatedStage")] string GatedStage,
    [property: JsonPropertyName("passed")] bool Passed,
    [property: JsonPropertyName("failures")] IReadOnlyList<string> Failures,
    [property: JsonPropertyName("ranAt")] DateTimeOffset RanAt,
    [property: JsonPropertyName("machine")] string Machine,
    [property: JsonPropertyName("stages")] IReadOnlyList<StageResult> Stages)
{
    public string Markdown()
    {
        var text = new StringBuilder();
        var culture = CultureInfo.InvariantCulture;
        var verdict = Passed ? "passed" : "FAILED";
        text.AppendLine(culture, $"## Search performance budget (RP.1.14): {verdict}{(IsBudgetRun ? string.Empty : " — not the budget run")}");
        text.AppendLine();
        text.AppendLine(culture, $"{Recipes:N0} synthetic recipes (library v{CorpusVersion}, seed {Seed}); gate p95 < {BudgetMs:0} ms on the **{GatedStage}** stage. {Machine}.");
        if (!IsBudgetRun)
        {
            text.AppendLine();
            text.AppendLine("**This is not the budget**, which is measured on 1,000,000 recipes; its figures say nothing about NF-03.");
        }

        if (IndexingSeconds > 0)
        {
            text.AppendLine(culture, $"Indexing took {IndexingSeconds / 60:0.0} minutes.");
        }

        foreach (var failure in Failures)
        {
            text.AppendLine(culture, $"- **{failure}**");
        }

        text.AppendLine();
        text.AppendLine("| Stage | Rate | Requests | Errors | Empty | p50 ms | p95 ms | p99 ms | max ms | max send lag ms |");
        text.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var stage in Stages)
        {
            text.AppendLine(culture, $"| {stage.Name} | {stage.RatePerSecond:0}/s | {stage.Requests:N0} of {stage.Expected:N0} | {stage.Errors} | {stage.EmptyWhereResultsExpected} | {stage.P50:0.0} | {stage.P95:0.0} | {stage.P99:0.0} | {stage.Max:0.0} | {stage.MaxSendLagMs:0.0} |");
        }

        var gated = Stages.FirstOrDefault(stage => stage.Name == GatedStage);
        if (gated is not null)
        {
            text.AppendLine();
            text.AppendLine(culture, $"By kind of search, {GatedStage} stage:");
            text.AppendLine();
            text.AppendLine("| Kind | Requests | Found nothing | p50 ms | p95 ms |");
            text.AppendLine("| --- | ---: | ---: | ---: | ---: |");
            foreach (var (kind, result) in gated.ByKind)
            {
                text.AppendLine(culture, $"| {kind} | {result.Requests:N0} | {result.Empty:N0} | {result.P50:0.0} | {result.P95:0.0} |");
            }
        }

        return text.ToString();
    }
}
