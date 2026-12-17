using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Community.Domain.Business;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Gateways;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reports;
using PantryCooks.Community.Domain.Managers.Reviews;

namespace PantryCooks.Community.Domain;

public static class CommunityDomain
{
    /// <summary>The producer name its events carry: the first segment of <c>Community.ModerationDecided</c>.</summary>
    public const string ServiceName = "Community";

    /// <summary>The context in the <c>community</c> schema and the queue's layers.</summary>
    public static TBuilder AddCommunityDomain<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddServiceDbContext<CommunityDbContext, TBuilder>(ServiceName);

        builder.Services.AddOptions<CommunityModerationOptions>()
            .Bind(builder.Configuration.GetSection(CommunityModerationOptions.SectionName))
            .ValidateOnStart();

        builder.Services.AddOptions<CommunityMadeItOptions>()
            .Bind(builder.Configuration.GetSection(CommunityMadeItOptions.SectionName))
            .Validate(options => options.MaxCheckInsADay > 0, "Community:MadeIts:MaxCheckInsADay must be positive.")
            .ValidateOnStart();

        builder.Services.AddOptions<CommunityProfileOptions>()
            .Bind(builder.Configuration.GetSection(CommunityProfileOptions.SectionName))
            .Validate(options => options.MaxEditsADay > 0, "Community:Profiles:MaxEditsADay must be positive.")
            .ValidateOnStart();

        builder.Services.AddOptions<CommunityReportOptions>()
            .Bind(builder.Configuration.GetSection(CommunityReportOptions.SectionName))
            .Validate(options => options.MaxReportsADay > 0, "Community:Reports:MaxReportsADay must be positive.")
            .ValidateOnStart();

        builder.Services.AddOptions<CommunityBlockOptions>()
            .Bind(builder.Configuration.GetSection(CommunityBlockOptions.SectionName))
            .Validate(options => options.MaxBlocks > 0, "Community:Blocks:MaxBlocks must be positive.")
            .ValidateOnStart();

        builder.Services.AddOptions<CommunityReviewOptions>()
            .Bind(builder.Configuration.GetSection(CommunityReviewOptions.SectionName))
            .Validate(options => options.MaxReviewsADay > 0, "Community:Reviews:MaxReviewsADay must be positive.")
            .Validate(options => options.ReconcileBatch > 0, "Community:Reviews:ReconcileBatch must be positive.")
            .ValidateOnStart();

        // Checked at startup, where a deployment notices: a host that scores but has nowhere to meter it would
        // either charge the wrong person or ask for work nothing pays for (RP.3.4).
        builder.Services.AddSingleton<IValidateOptions<CommunityModerationOptions>, CommunityModerationOptionsValidator>();

        AddCommunity(builder.Services);
        return builder;
    }

    /// <summary>The queue's layers. Tests call it beside their own context.</summary>
    internal static IServiceCollection AddCommunity(IServiceCollection services)
    {
        // Registered here as well as bound above, so every layer has options whichever entry point built the host: a
        // test host that calls this alone must still get a working default rather than an empty one.
        services.AddOptions<CommunityModerationOptions>();
        services.AddOptions<CommunityReviewOptions>();
        services.AddOptions<CommunityMadeItOptions>();
        services.AddOptions<CommunityProfileOptions>();
        services.AddOptions<CommunityReportOptions>();
        services.AddOptions<CommunityBlockOptions>();

        services.AddScoped<IModerationFacade, ModerationFacade>();
        services.AddScoped<IAuthorModerationFacade, AuthorModerationFacade>();
        services.AddScoped<IModerationIntakeFacade, ModerationIntakeFacade>();
        services.AddScoped<IModerationScoringFacade, ModerationScoringFacade>();
        services.AddScoped<IModerationQueueReadFacade, ModerationQueueReadFacade>();
        services.AddScoped<ICommunityErasureFacade, CommunityErasureFacade>();
        services.AddScoped<IRecipeReviewFacade, RecipeReviewFacade>();
        services.AddScoped<IMyReviewFacade, MyReviewFacade>();
        services.AddScoped<IReviewProjectionFacade, ReviewProjectionFacade>();
        services.AddScoped<IReviewReconcileFacade, ReviewReconcileFacade>();
        services.AddScoped<IRecipeMadeItFacade, RecipeMadeItFacade>();
        services.AddScoped<IMyMadeItFacade, MyMadeItFacade>();
        services.AddScoped<ICommunityPictureFacade, CommunityPictureFacade>();
        services.AddScoped<IPublicProfileFacade, PublicProfileFacade>();
        services.AddScoped<IMyProfileFacade, MyProfileFacade>();
        services.AddScoped<IMyReportFacade, MyReportFacade>();
        services.AddScoped<IMyBlockFacade, MyBlockFacade>();

        services.AddScoped<IModerationBusiness, ModerationBusiness>();
        services.AddScoped<IReviewBusiness, ReviewBusiness>();
        services.AddScoped<IReviewProjectionBusiness, ReviewProjectionBusiness>();
        services.AddScoped<IMadeItBusiness, MadeItBusiness>();
        services.AddScoped<ICommunityPictureProjectionBusiness, CommunityPictureProjectionBusiness>();
        services.AddScoped<IProfileBusiness, ProfileBusiness>();
        services.AddScoped<IReportBusiness, ReportBusiness>();
        services.AddScoped<IBlockBusiness, BlockBusiness>();

        services.AddScoped<IModerationDataLayer, ModerationDataLayer>();
        services.AddScoped<IModerationRepository, ModerationRepository>();
        services.AddScoped<IReviewDataLayer, ReviewDataLayer>();
        services.AddScoped<IReviewRepository, ReviewRepository>();
        services.AddScoped<IMadeItDataLayer, MadeItDataLayer>();
        services.AddScoped<IMadeItRepository, MadeItRepository>();
        services.AddScoped<IProfileDataLayer, ProfileDataLayer>();
        services.AddScoped<IProfileRepository, ProfileRepository>();
        services.AddScoped<IReportDataLayer, ReportDataLayer>();
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddScoped<IBlockDataLayer, BlockDataLayer>();
        services.AddScoped<IBlockRepository, BlockRepository>();

        // Another PantryCooks service is an external system: Recipes' typed internal client is called from a Gateway
        // class (.claude/rules/backend.md). The client itself is registered by the Api, which owns the credential.
        services.AddScoped<IRecipesPublicationGateway, RecipesPublicationGateway>();

        ProblemResults.RegisterCodes(typeof(CommunityErrorCodes).Assembly);
        return services;
    }
}

/// <summary>
/// The moderation settings a host refuses to start with (RP.3.4).
/// </summary>
/// <remarks>
/// One check, and it is the one whose symptom would appear furthest from its cause: a deployment that scores with no
/// account to meter it against would write a command naming an empty account, and the AI service would refuse it per
/// item with nothing on any screen to say why.
/// </remarks>
internal sealed class CommunityModerationOptionsValidator : IValidateOptions<CommunityModerationOptions>
{
    public ValidateOptionsResult Validate(string? name, CommunityModerationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return options.ScoringEnabled && ModerationScoringAccount.Resolve(options) is null
            ? ValidateOptionsResult.Fail(
                $"{CommunityModerationOptions.SectionName}:ScoringAccountId must be an account the AI allowance is "
                + "metered against. Scoring is the platform's work and is never charged to the author of the thing "
                + "being judged, so it cannot fall back to one.")
            : ValidateOptionsResult.Success;
    }
}
