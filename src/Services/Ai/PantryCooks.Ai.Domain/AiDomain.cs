using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PantryCooks.Ai.Domain.Business;
using PantryCooks.Ai.Domain.Data;
using PantryCooks.Ai.Domain.Facade;
using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.Ai.Domain.Managers.Prompts;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.Community.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;

namespace PantryCooks.Ai.Domain;

public static class AiDomain
{
    /// <summary>The producer name its events carry: the first segment of <c>Ai.AiTaskCompleted</c>.</summary>
    public const string ServiceName = "Ai";

    /// <summary>The context in the <c>ai</c> schema, the gateway, the allowance and the guardrails.</summary>
    /// <param name="builder">The host.</param>
    /// <param name="capabilities">
    /// Where a capability declares itself, beside its handler. Moderation pre-scoring (AI-07, RP.3.4) is the first,
    /// and <c>AddModerationScoring</c> registers the pair; a host that declared one without the other is refused by
    /// <c>AiCapabilityCheck</c> before it serves anything (PC-273, PC-289).
    /// </param>
    public static TBuilder AddAiDomain<TBuilder>(
        this TBuilder builder, Action<AiTaskCatalog>? capabilities = null)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddServiceDbContext<AiDbContext, TBuilder>(ServiceName);

        builder.Services.AddOptions<AiGatewayOptions>()
            .Bind(builder.Configuration.GetSection(AiGatewayOptions.SectionName))
            .ValidateOnStart();

        builder.Services.AddOptions<AiQuotaOptions>()
            .Bind(builder.Configuration.GetSection(AiQuotaOptions.SectionName))
            .ValidateOnStart();

        // Checked at startup rather than when a cook asks: an allowance that reserves for fewer calls than the gateway
        // is allowed to make admits past the allowance by construction, and a period anchored to a day some months do
        // not have rolls on different dates in different months.
        builder.Services.AddSingleton<IValidateOptions<AiQuotaOptions>, AiQuotaOptionsValidator>();

        AddAi(builder.Services, capabilities);
        return builder;
    }

    /// <summary>The service's layers. Tests call it beside their own context.</summary>
    internal static IServiceCollection AddAi(IServiceCollection services, Action<AiTaskCatalog>? capabilities = null)
    {
        // Registered before the building blocks' own ICurrentCaller, which is a TryAdd, so the account a run declares
        // is what the schema's query filter follows (IAiAccountContext).
        services.TryAddScoped<IAiAccountContext, AiAccountContext>();

        services.AddScoped<IAiAllowanceFacade, AiAllowanceFacade>();
        services.AddScoped<IAiTaskIntakeFacade, AiTaskIntakeFacade>();
        services.AddScoped<IAiMaintenanceFacade, AiMaintenanceFacade>();
        services.AddScoped<IAiErasureFacade, AiErasureFacade>();

        services.AddScoped<IAiMeteringBusiness, AiMeteringBusiness>();
        services.AddScoped<IAiTaskBusiness, AiTaskBusiness>();

        services.AddScoped<IAiDataLayer, AiDataLayer>();
        services.AddScoped<IAiMeteringRepository, AiMeteringRepository>();
        services.AddScoped<IAiTaskRepository, AiTaskRepository>();

        services.AddScoped<IAiCompletionGateway, AiCompletionGateway>();

        // The conservative fallback. PantryCooks.Ai.Provider registers its own over this one, which is what makes a
        // safety block distinguishable from a dropped connection — and therefore never retried.
        services.TryAddSingleton<IAiFailureClassifier, DefaultAiFailureClassifier>();

        // Loaded and validated here, during registration, so a malformed or duplicated template stops the host rather
        // than surfacing inside a cook's request (.claude/rules/ai.md).
        services.TryAddSingleton<IPromptTemplateStore>(
            EmbeddedPromptTemplateStore.Load(typeof(AiDomain).Assembly));

        var catalog = new AiTaskCatalog();
        capabilities?.Invoke(catalog);
        services.AddSingleton(catalog);

        // A capability is a handler, a loaded template and a matching safety class, or it is not offered (PC-273).
        // Checked before the host serves anything: a kind declared with nothing registered to do it would otherwise
        // accept work and leave a cook waiting.
        services.AddHostedService<AiCapabilityCheckService>();

        AddProviderResilience(services);

        ProblemResults.RegisterCodes(typeof(AiErrorCodes).Assembly);
        return services;
    }

    /// <summary>
    /// Moderation pre-scoring (AI-07, RP.3.4): the handler, its catalogue entry and the gateway it reads the queued
    /// item through — registered together, because a kind a deployment accepts with nothing registered to do it is
    /// work a cook waits for for ever (PC-273).
    /// </summary>
    /// <remarks>
    /// The internal client itself is the host's to register (<c>AddInternalServiceClient</c>), because only a host
    /// knows about service discovery and tokens. Where none is registered the gateway reports no such item and the
    /// capability fails the task with a reason, rather than the host failing to start.
    /// </remarks>
    public static TBuilder AddModerationScoring<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddScoped<IAiTaskHandler, Managers.Moderation.ModerationScoreHandler>();

        // The real gateway where the host registered Community's typed client, and the one that reports no such item
        // where it did not — the Api, which runs no task, and a test host. A factory rather than two registrations,
        // because "is there a client?" is a question about the host and not about this capability, and a host that
        // declared the capability without the client must still start.
        builder.Services.TryAddScoped<IModerationQueueGateway>(provider =>
            provider.GetService<CommunityInternalClient>() is { } community
                ? new ModerationQueueGateway(community)
                : new UnreachableModerationQueueGateway());

        return builder;
    }

    /// <summary>
    /// The three submission-assist capabilities (AI-04, RP.3.6): tags, the readings of the ingredient lines the
    /// parser was not sure of, and a per-line nutrition estimate — each a handler, a template and an estimate, and
    /// all three reading the member's own draft through the same gateway (PC-273).
    /// </summary>
    /// <remarks>
    /// Three rather than one, and that is structural: <c>PromptEnvelopePolicy.CautionFor</c> gives one class's
    /// caution to one prompt, and these need three different ones — <c>None</c>, <c>DietaryOrAllergen</c> and
    /// <c>NutritionEstimate</c>. One capability covering all three would have to send a weaker caution than two of
    /// its parts call for (PC-274).
    /// </remarks>
    public static TBuilder AddRecipeAssist<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddScoped<IAiTaskHandler, Managers.RecipeAssist.RecipeTagsHandler>();
        builder.Services.AddScoped<IAiTaskHandler, Managers.RecipeAssist.RecipeLineParseHandler>();
        builder.Services.AddScoped<IAiTaskHandler, Managers.RecipeAssist.RecipeNutritionHandler>();

        // The real gateway where the host registered Recipes' typed client, and the one that reports the draft
        // unreachable where it did not — the Api, which runs no task, and a test host. The same factory shape
        // AddModerationScoring uses, and for the same reason: whether there is a client is a question about the
        // host, and a host that declared the capability must still start.
        builder.Services.TryAddScoped<IRecipeDraftGateway>(provider =>
            provider.GetService<RecipesInternalClient>() is { } recipes
                ? new RecipeDraftGateway(recipes)
                : new UnreachableRecipeDraftGateway());

        return builder;
    }

    /// <summary>The capabilities this build of the platform offers, declared for every host that runs them.</summary>
    /// <remarks>
    /// One list, read by the Api and the Worker alike: a catalogue the two hosts filled separately could disagree
    /// about what this deployment offers, and the Worker's answer is the one a cook waits on.
    /// </remarks>
    public static void Capabilities(AiTaskCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        catalog.Add(Managers.Moderation.ModerationScoreHandler.Descriptor);
        catalog.Add(Managers.RecipeAssist.RecipeTagsHandler.Descriptor);
        catalog.Add(Managers.RecipeAssist.RecipeLineParseHandler.Descriptor);
        catalog.Add(Managers.RecipeAssist.RecipeNutritionHandler.Descriptor);
    }

    /// <summary>
    /// The pipeline every provider call runs inside: one attempt deadline, a little jittered backoff, and a breaker
    /// that sheds calls when a provider is plainly down.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Its thresholds live here, in one place, rather than on the gateway's options — having them in two places would
    /// mean two answers. What it retries is decided elsewhere: only an
    /// <see cref="AiTransientFailureException"/> is handled, and the classifier decides what becomes one. That is what
    /// makes "a safety block is never retried" true rather than aspirational.
    /// </para>
    /// <para>
    /// A minute is the attempt deadline, because a long answer from a reasoning model legitimately takes tens of
    /// seconds; two retries, because a third costs a cook's allowance more than it buys.
    /// </para>
    /// </remarks>
    private static void AddProviderResilience(IServiceCollection services) =>
        services.AddResiliencePipeline(AiResilience.PipelineKey, (pipeline, _) => pipeline
            .AddTimeout(TimeSpan.FromMinutes(1))
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = TimeSpan.FromSeconds(1),
                ShouldHandle = arguments =>
                    ValueTask.FromResult(arguments.Outcome.Exception is AiTransientFailureException),
            })
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                FailureRatio = 0.5,
                SamplingDuration = TimeSpan.FromSeconds(30),
                MinimumThroughput = 10,
                BreakDuration = TimeSpan.FromSeconds(15),
                ShouldHandle = arguments =>
                    ValueTask.FromResult(arguments.Outcome.Exception is AiTransientFailureException),
            }));
}

/// <summary>
/// The allowance settings a host refuses to start with (RP.3.3).
/// </summary>
/// <remarks>
/// Each of these is a misconfiguration whose symptom would appear far from its cause: an under-reserving run that
/// admits past the allowance, a period that skips a month, an unpriced capability that is metered as free. Checked at
/// startup, where a deployment notices.
/// </remarks>
internal sealed class AiQuotaOptionsValidator(IOptions<AiGatewayOptions> gateway) : IValidateOptions<AiQuotaOptions>
{
    public ValidateOptionsResult Validate(string? name, AiQuotaOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        var corrections = gateway.Value.MaxSchemaCorrections;

        if (options.DefaultAllowance < 0m)
        {
            failures.Add($"{AiQuotaOptions.SectionName}:DefaultAllowance may not be negative.");
        }

        if (options.DefaultUnit is AiQuotaUnit.Unspecified)
        {
            failures.Add($"{AiQuotaOptions.SectionName}:DefaultUnit must be Credits or Tokens.");
        }

        if (options.DefaultPeriodLength is AiQuotaPeriodLength.Unspecified)
        {
            failures.Add($"{AiQuotaOptions.SectionName}:DefaultPeriodLength must be Daily, Weekly or Monthly.");
        }

        if (options.DefaultPeriodLength is AiQuotaPeriodLength.Monthly
            && (options.DefaultPeriodAnchor < 1 || options.DefaultPeriodAnchor > AiQuotaPolicy.MonthlyAnchorMax))
        {
            failures.Add(
                $"{AiQuotaOptions.SectionName}:DefaultPeriodAnchor must be between 1 and "
                + $"{AiQuotaPolicy.MonthlyAnchorMax} for a monthly period, so every month has the day.");
        }

        if (!AiQuotaPeriodCalculator.IsKnownTimeZone(options.DefaultTimeZoneId))
        {
            failures.Add(
                $"{AiQuotaOptions.SectionName}:DefaultTimeZoneId is not a zone this machine can resolve.");
        }

        if (options.DefaultTaskEstimate <= 0m)
        {
            failures.Add(
                $"{AiQuotaOptions.SectionName}:DefaultTaskEstimate must be above zero. A zero estimate would make an "
                + "unpriced capability unmetered, which is the one thing a metered hold cannot allow.");
        }

        if (options.EstimatedCallsPerRun < corrections + 1)
        {
            failures.Add(
                $"{AiQuotaOptions.SectionName}:EstimatedCallsPerRun is {options.EstimatedCallsPerRun} but "
                + $"{AiGatewayOptions.SectionName}:MaxSchemaCorrections is {corrections}, so a run may make "
                + $"{corrections + 1} calls. A hold that reserves for fewer admits past the allowance by "
                + "construction.");
        }

        if (options.TokensPerCredit <= 0m)
        {
            failures.Add($"{AiQuotaOptions.SectionName}:TokensPerCredit must be above zero.");
        }

        if (options.NearlySpentFraction is <= 0m or >= 1m)
        {
            failures.Add($"{AiQuotaOptions.SectionName}:NearlySpentFraction must be above 0 and below 1.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
