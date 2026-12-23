using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Mail;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Identity.Domain.Business;
using PantryCooks.Identity.Domain.Data;
using PantryCooks.Identity.Domain.Facade;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Gateways.Smtp;
using PantryCooks.Identity.Domain.Managers.Accounts;

namespace PantryCooks.Identity.Domain;

public static class IdentityDomain
{
    /// <summary>The producer name its events will carry: the first segment of <c>Identity.AccountRegistered</c>.</summary>
    public const string ServiceName = "Identity";

    /// <summary>
    /// The context in the <c>identity</c> schema, ASP.NET Core Identity on it, the key ring its tokens are protected
    /// with, the account seam, and the mail server account email goes through.
    /// </summary>
    public static TBuilder AddIdentityDomain<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddServiceDbContext<IdentityDbContext, TBuilder>(ServiceName);

        // One key ring for every instance, kept beside the accounts, so a link sent by one instance works on another
        // and after a restart.
        builder.Services.AddDataProtection()
            .SetApplicationName("PantryCooks.Identity")
            .PersistKeysToDbContext<IdentityDbContext>()
            .ProtectKeysAtRest(builder.Configuration, builder.Environment);

        AddAccounts(builder.Services);
        AddAccountMessages(builder.Services, builder.Configuration);
        ProblemResults.RegisterCodes(typeof(AccountErrorCodes).Assembly);
        return builder;
    }

    /// <summary>Identity Core on the service's context, and the account layers. Tests call it beside their own context.</summary>
    internal static IServiceCollection AddAccounts(IServiceCollection services)
    {
        services.AddIdentityCore<Account>(options =>
            {
                // NIST SP 800-63B: a length range, no composition rules. The maximum is checked in Business.
                options.Password.RequiredLength = AccountPolicy.PasswordMinLength;
                options.Password.RequiredUniqueChars = 1;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = AccountPolicy.MaxFailedSignInAttempts;
                options.Lockout.DefaultLockoutTimeSpan = AccountPolicy.LockoutDuration;

                // The user name is the email address, which Business has already checked; Identity's narrower
                // character list would refuse addresses that are valid.
                options.User.RequireUniqueEmail = true;
                options.User.AllowedUserNameCharacters = string.Empty;
                options.SignIn.RequireConfirmedEmail = true;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<IdentityDbContext>()
            .AddDefaultTokenProviders();

        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = AccountPolicy.TokenLifetime);

        services.AddScoped<IAccountFacade, AccountFacade>();
        services.AddScoped<ISessionFacade, SessionFacade>();
        services.AddScoped<IAccountBusiness, AccountBusiness>();
        services.AddScoped<IAccountDataLayer, AccountDataLayer>();
        services.AddScoped<IAccountRepository, AccountRepository>();

        services.AddScoped<IPreferencesFacade, PreferencesFacade>();
        services.AddScoped<IPreferencesBusiness, PreferencesBusiness>();
        services.AddScoped<IPreferencesDataLayer, PreferencesDataLayer>();
        services.AddScoped<IPreferencesRepository, PreferencesRepository>();

        services.AddScoped<IIdentityTransactions, IdentityTransactions>();

        services.AddScoped<IConsentFacade, ConsentFacade>();
        services.AddScoped<IConsentBusiness, ConsentBusiness>();
        services.AddScoped<IConsentDataLayer, ConsentDataLayer>();
        services.AddScoped<IConsentRepository, ConsentRepository>();

        services.AddScoped<IDataRightsFacade, DataRightsFacade>();
        services.AddScoped<IAccountDeletionFacade, AccountDeletionFacade>();
        services.AddScoped<IDataRightsBusiness, DataRightsBusiness>();
        services.AddScoped<IDataRightsDataLayer, DataRightsDataLayer>();
        services.AddScoped<IDataRightsRepository, DataRightsRepository>();

        // Identity deletes an account's analytics rows in the erasure's own transaction (RP.0.11, PC-82;
        // DataRightsRepository.EraseAccountAsync), so a row recorded here may name the account that consented.
        services.ErasesAnalyticsAccounts();
        return services;
    }

    /// <summary>
    /// SMTP to the <c>mail</c> connection: Mailpit locally (PC-33). Without one the service still starts and every
    /// email is reported not sent, as an integration that is not configured reads (<c>.claude/rules/aspire.md</c>).
    /// </summary>
    internal static void AddAccountMessages(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AccountMessageOptions>()
            .Bind(configuration.GetSection(AccountMessageOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        if (SmtpEndpoint.Parse(configuration.GetConnectionString(SmtpEndpoint.ConnectionName)) is { } endpoint)
        {
            services.AddSingleton(endpoint);
            services.AddSingleton<IAccountMessageTransport, SmtpAccountMessageGateway>();
        }
        else
        {
            services.AddSingleton<IAccountMessageTransport, NotConfiguredAccountMessageGateway>();
        }

        // Off the request: the queue answers at once, and the sender delivers behind it (RP.0.5 review).
        services.AddSingleton<AccountMessageQueue>();
        services.AddSingleton<IAccountMessageGateway>(provider => provider.GetRequiredService<AccountMessageQueue>());
        services.AddHostedService<AccountMessageSender>();
    }
}

/// <summary>No mail server is configured: nothing is sent, and each attempt says so once in the log.</summary>
internal sealed class NotConfiguredAccountMessageGateway(ILogger<NotConfiguredAccountMessageGateway> logger) : IAccountMessageTransport
{
    public Task<bool> SendAsync(AccountMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        logger.LogWarning("Account email is not configured (no '{Connection}' connection string); {Kind} email for account {AccountId} not sent.",
            SmtpEndpoint.ConnectionName, message.Kind, message.AccountId);
        return Task.FromResult(false);
    }
}
