using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Commerce.Domain.Business;
using PantryCooks.Commerce.Domain.Managers.Ads;

namespace PantryCooks.Commerce.Domain.Facade;

/// <summary>
/// The ad slots a public page draws (<c>/api/v1/ads/slots</c>, MN-01, RP.4.7). It takes no caller, so its answer cannot
/// vary by one. An ad-free membership (ED-07) is a decision about a caller, and arrives with the prompt that has one.
/// </summary>
public interface IAdSlotFacade
{
    /// <param name="page">One of <see cref="AdPages"/>.</param>
    OperationResult<AdSlotsServiceModel> ForPage(string? page);
}

internal sealed class AdSlotFacade(IAdSlotBusiness slots) : IAdSlotFacade
{
    public OperationResult<AdSlotsServiceModel> ForPage(string? page) => slots.ForPage(page);
}
