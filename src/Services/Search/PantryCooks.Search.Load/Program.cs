using System.Globalization;
using System.Text.Json;
using Meilisearch;
using PantryCooks.Search.Domain.Gateways;
using PantryCooks.Search.Domain.Managers.Documents;
using PantryCooks.Search.Domain.Managers.Querying;
using PantryCooks.Search.Load;

// The search performance budget (RP.1.14, NF-03): "search answers in under 300 ms at p95 on a 1M-recipe index".
//
// 1. A million synthetic recipes from a fixed seed, built with Search's own document builder and synonyms, are put in a
//    real Meilisearch through Search's own gateway.
// 2. Search's real Api is hosted in this process against that engine, and the approved query mix is sent at a fixed
//    rate: a warm-up, the gated steady stage (20 requests a second for five minutes), and a headroom stage (50 a
//    second, reported only). Then the same mix straight at the engine, for its own processing time.
// 3. The figures go to a JSON and a Markdown report (and the CI job summary), and the exit code says whether the steady
//    stage sent every request, held p95 < 300 ms with under 0.1% errors, and found recipes where it should have.
//
// The engine is named by PANTRYCOOKS_SEARCH_ENGINE ("Endpoint=http://localhost:7700;MasterKey=...") or --engine. It must
// be a throwaway one: building the library deletes its `recipes` index, so an engine not on this machine needs
// --disposable-engine. --reuse keeps a library already built (settings and synonyms applied again).
// Options: --recipes N, --steady S, --warmup S, --headroom-rate R, --headroom S, --engine-stage S, --reuse,
// --disposable-engine, --report DIR. Only 1,000,000 recipes with a five-minute steady stage is the budget; a smaller run
// says it is not. The gated rate is fixed at 20 a second. .github/workflows/search-load.yml runs it weekly.

const double BudgetMs = 300;
const double MaxErrorRate = 0.001;
const double MaxEmptyRate = 0.01;
const int BudgetRecipes = 1_000_000;
const int GatedRate = 20;

var options = Options.Parse(args);
var engine = options.Text("engine") ?? Environment.GetEnvironmentVariable("PANTRYCOOKS_SEARCH_ENGINE");
if (!EngineSettings.TryParse(engine, out var endpoint, out var masterKey))
{
    Console.Error.WriteLine("Name the engine with PANTRYCOOKS_SEARCH_ENGINE or --engine \"Endpoint=http://...;MasterKey=...\".");
    return 2;
}

// Building the library deletes the engine's `recipes` index, so it is only ever done to a throwaway engine: one on this
// machine, or one the caller vouches for.
if (!options.Flag("reuse") && !endpoint.IsLoopback && !options.Flag("disposable-engine"))
{
    Console.Error.WriteLine($"{endpoint.Host} is not this machine. Building the library deletes its recipes index: pass --disposable-engine if it is a throwaway engine.");
    return 2;
}

var recipes = options.Number("recipes", BudgetRecipes);
var steady = TimeSpan.FromSeconds(options.Number("steady", 300));
var warmup = TimeSpan.FromSeconds(options.Number("warmup", 30));
var headroomRate = options.Number("headroom-rate", 50);
var headroom = TimeSpan.FromSeconds(options.Number("headroom", 60));
var engineStage = TimeSpan.FromSeconds(options.Number("engine-stage", 60));
var reportDirectory = options.Text("report") ?? Path.Combine(Environment.CurrentDirectory, "artifacts", "search-load");

// The budget is the gate at its stated size and length (PC-185); anything else is a smaller check, said to be one.
var isBudgetRun = recipes == BudgetRecipes && steady >= TimeSpan.FromMinutes(5);
using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, press) =>
{
    press.Cancel = true;
    cancel.Cancel();
};

var client = new MeilisearchClient(endpoint.ToString().TrimEnd('/'), masterKey);
var corpus = SyntheticCorpus.Load();
var stages = new List<StageResult>();
var failures = new List<string>();
var indexing = TimeSpan.Zero;

try
{
    indexing = await new SyntheticIndex(client, corpus, Console.Out).EnsureAsync(recipes, options.Flag("reuse"), cancel.Token);

    await using var host = new SearchApiHost(engine!, corpus);
    using var http = host.CreateClient();

    async Task<Answer> ThroughTheApi(LoadQuery query, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(query.PathAndQuery(), cancellationToken);
        var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return new Answer(false, 0);
        }

        using var page = JsonDocument.Parse(body);
        return new Answer(true, page.RootElement.GetProperty("results").GetArrayLength());
    }

    async Task RunAsync(string name, double perSecond, TimeSpan length, QueryMix mix, Func<LoadQuery, CancellationToken, Task<Answer>> send)
    {
        await Console.Out.WriteLineAsync($"Stage {name}: {perSecond}/s for {length.TotalSeconds}s");
        var result = await LoadRun.StageAsync(name, perSecond, length, mix.Next, query => query.Kind, send, cancel.Token);
        await Console.Out.WriteLineAsync(
            $"  {result.Requests:N0} requests, {result.Errors} errors, {result.EmptyWhereResultsExpected} empty, p50 {result.P50:0.0} ms, p95 {result.P95:0.0} ms, p99 {result.P99:0.0} ms");
        stages.Add(result);
    }

    // Each stage draws its own sequence from its own seed, on the scheduling loop, so a run is repeatable stage by stage.
    await RunAsync("warm-up", GatedRate, warmup, new QueryMix(corpus, 1), ThroughTheApi);
    stages.Clear();
    await RunAsync("steady", GatedRate, steady, new QueryMix(corpus, 2), ThroughTheApi);
    await RunAsync("headroom", headroomRate, headroom, new QueryMix(corpus, 3), ThroughTheApi);

    // The engine's own processing time for the same mix, so the Api's share of the total is visible.
    var recipesIndex = client.Index(SearchIndexSchema.RecipesIndex);
    var engineMix = new QueryMix(corpus, 4);
    await RunAsync("engine-processing", GatedRate, engineStage, engineMix, async (query, cancellationToken) =>
    {
        var answer = await recipesIndex.SearchAsync<JsonElement>(
            query.Words,
            new SearchQuery
            {
                Offset = query.Offset,
                Limit = SearchLimits.DefaultPageSize,
                Sort = MeilisearchIndexGateway.SortFor(query.Sort),
                Filter = MeilisearchIndexGateway.FilterFor(engineMix.Filters(query), engineMix.FacetFilters(query)),

                // Every first page asks for the facets' counts (RP.1.16), so the engine's own stage does too; the
                // extra query a chosen facet costs is the Api's, and is measured in the stages that go through it.
                Facets = [.. SearchFacets.All.Select(SearchFacets.FieldOf).Distinct(StringComparer.Ordinal)],
                AttributesToRetrieve = SearchIndexSchema.Retrieved,
            },
            cancellationToken);
        return new Answer(true, answer.Hits.Count, answer.ProcessingTimeMs);
    });
}
#pragma warning disable CA1031 // A run that cannot finish still reports why, and fails.
catch (Exception exception) when (!cancel.IsCancellationRequested)
#pragma warning restore CA1031
{
    failures.Add($"The run did not finish: {exception.GetType().Name}: {exception.Message}");
}

var gated = stages.FirstOrDefault(stage => stage.Name == "steady");
if (gated is null)
{
    failures.Add("The steady stage did not run.");
}
else
{
    if (gated.Requests != gated.Expected)
    {
        failures.Add($"The steady stage sent {gated.Requests:N0} requests, not {gated.Expected:N0}.");
    }

    if (gated.P95 >= BudgetMs)
    {
        failures.Add($"p95 {gated.P95:0.0} ms is not under {BudgetMs:0} ms.");
    }

    if (gated.ErrorRate >= MaxErrorRate)
    {
        failures.Add($"{gated.ErrorRate:P2} of requests failed; at most {MaxErrorRate:P1} may.");
    }

    // A search that answers fast with nothing is not a search that met its budget.
    if (gated.EmptyRate >= MaxEmptyRate)
    {
        failures.Add($"{gated.EmptyRate:P1} of searches that should have found recipes found none; at most {MaxEmptyRate:P0} may.");
    }

    if (gated.ResultsWhereNoneExpected > 0)
    {
        failures.Add($"{gated.ResultsWhereNoneExpected} searches for words no recipe has found something.");
    }
}

var report = new LoadReport(
    SyntheticCorpus.Version,
    recipes,
    SyntheticCorpus.Seed,
    isBudgetRun,
    indexing.TotalSeconds,
    BudgetMs,
    "steady",
    failures.Count == 0,
    failures,
    TimeProvider.System.GetUtcNow(),
    $"{Environment.ProcessorCount} logical processors, {Environment.OSVersion}",
    stages);

Directory.CreateDirectory(reportDirectory);
await File.WriteAllTextAsync(
    Path.Combine(reportDirectory, "search-load.json"),
    JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
var markdown = report.Markdown();
await File.WriteAllTextAsync(Path.Combine(reportDirectory, "search-load.md"), markdown);
if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary)
{
    await File.AppendAllTextAsync(summary, markdown);
}

await Console.Out.WriteLineAsync();
await Console.Out.WriteLineAsync(markdown);
return report.Passed ? 0 : 1;

/// <summary>The command line: <c>--name value</c> pairs and bare <c>--flag</c>s.</summary>
internal sealed class Options
{
    private readonly Dictionary<string, string?> values = new(StringComparer.OrdinalIgnoreCase);

    public static Options Parse(string[] args)
    {
        var options = new Options();
        for (var at = 0; at < args.Length; at++)
        {
            if (!args[at].StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            var name = args[at][2..];
            var value = at + 1 < args.Length && !args[at + 1].StartsWith("--", StringComparison.Ordinal) ? args[++at] : null;
            options.values[name] = value;
        }

        return options;
    }

    public string? Text(string name) => values.GetValueOrDefault(name);

    public int Number(string name, int fallback) =>
        values.GetValueOrDefault(name) is { } text ? int.Parse(text, CultureInfo.InvariantCulture) : fallback;

    public bool Flag(string name) => values.ContainsKey(name);
}

/// <summary>The engine's connection string, as the AppHost's Meilisearch resource writes it.</summary>
internal static class EngineSettings
{
    public static bool TryParse(string? text, out Uri endpoint, out string masterKey)
    {
        endpoint = null!;
        masterKey = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .Where(part => part.Length == 2)
            .ToDictionary(part => part[0].Trim(), part => part[1].Trim(), StringComparer.OrdinalIgnoreCase);

        if (!parts.TryGetValue("Endpoint", out var address) || !parts.TryGetValue("MasterKey", out var key)
            || !Uri.TryCreate(address, UriKind.Absolute, out var uri) || key.Length == 0)
        {
            return false;
        }

        endpoint = uri;
        masterKey = key;
        return true;
    }
}
