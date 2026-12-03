using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Media.Contracts;

/// <summary>The Media service's names, as the rest of the platform refers to it.</summary>
public static class MediaService
{
    /// <summary>Its token audience, schema, topic prefix and Aspire resource prefix.</summary>
    public const string Name = "media";

    /// <summary>The queue it accepts commands on (<c>.claude/rules/messaging.md</c>, "Topology").</summary>
    public const string RequestQueue = "media-requests";
}

/// <summary>
/// Render one stored upload: strip its metadata and write the responsive renditions (RP.1.1). Sent to
/// <see cref="MediaService.RequestQueue"/> from the upload's own transaction, so the work survives the request that
/// asked for it, and handled by <c>PantryCooks.Media.Worker</c> exactly once.
/// </summary>
/// <remarks>
/// It carries ids only. The bytes stay in private object storage, where the worker reads them from through Media's
/// own gateway; nothing of the picture travels on the bus.
/// </remarks>
/// <param name="AssetId">The asset.</param>
/// <param name="AssetVersionId">The stored version to render: the original the upload wrote.</param>
/// <param name="AccountId">The account the asset belongs to, revalidated by the handler before anything is read.</param>
[IntegrationCommand("Media.ProcessAsset", 1, MediaService.RequestQueue)]
public sealed record ProcessAssetV1(Guid AssetId, Guid AssetVersionId, string AccountId)
    : IIntegrationCommand, IAccountMessage;

/// <summary>
/// Media has erased everything it held about an account, bytes included (<c>.claude/rules/tenancy.md</c>,
/// "Ownership across services"). Identity's answer to its own <c>AccountDeletionRequested</c>, which completes the
/// deletion once every participating service has answered (PC-53).
/// </summary>
/// <param name="AccountId">The account that was erased.</param>
/// <param name="ErasedAt">When Media finished erasing it.</param>
[IntegrationEvent("Media.AccountDataErased", 1)]
public sealed record AccountDataErasedV1(string AccountId, DateTimeOffset ErasedAt)
    : IIntegrationEvent, IAccountMessage;
