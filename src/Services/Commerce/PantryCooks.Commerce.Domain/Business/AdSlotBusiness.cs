using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Ads;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Commerce.Domain.Managers.Ads;

namespace PantryCooks.Commerce.Domain.Business;

/// <summary>Which ad slots a public page draws (MN-01, RP.4.7). It is told the page and never who is reading it.</summary>
internal interface IAdSlotBusiness
{
    OperationResult<AdSlotsServiceModel> ForPage(string? page);
}

internal sealed partial class AdSlotBusiness(IOptions<AdOptions> options, ILogger<AdSlotBusiness> logger) : IAdSlotBusiness
{
    public OperationResult<AdSlotsServiceModel> ForPage(string? page)
    {
        if (page is null || !AdSlots.ByPage.TryGetValue(page, out var slots))
        {
            return OperationError.ForField(
                AdErrorCodes.PageInvalid, "There are no ads on that page.", "page", $"Ask for one of: {string.Join(", ", AdSlots.ByPage.Keys)}.");
        }

        var configured = options.Value.FrameUrl;
        if (AdFrameAddress.Read(configured) is not { } frame)
        {
            if (!string.IsNullOrWhiteSpace(configured))
            {
                LogUnusable(logger, AdFrameAddress.ConfigurationKey);
            }

            return new AdSlotsServiceModel([]);
        }

        return new AdSlotsServiceModel([.. slots.Select(slot => new AdSlotServiceModel(slot, WithSlot(frame.Url, slot)))]);
    }

    private static string WithSlot(Uri frame, string slot) =>
        new UriBuilder(frame) { Query = $"{frame.Query.TrimStart('?')}{(frame.Query.Length > 1 ? "&" : string.Empty)}slot={slot}" }
            .Uri.AbsoluteUri;

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Key} is set and is not an https address a public page may frame, so no page carries ads.")]
    private static partial void LogUnusable(ILogger logger, string key);
}
