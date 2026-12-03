using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Media.Contracts;
using PantryCooks.Media.Domain;
using PantryCooks.Media.Domain.Business;
using PantryCooks.Media.Domain.Facade;
using PantryCooks.Media.Domain.Gateways.Scanning;
using PantryCooks.Media.Domain.Gateways.Storage;
using PantryCooks.Media.Domain.Managers.Assets;

namespace PantryCooks.Media.Tests.Support;

/// <summary>
/// Media's domain on in-memory SQLite (<see cref="ServiceTestHost{TContext}"/>), with an object store and a scanner
/// a test drives. Everything between the controller and those two is the code that runs in production: the bounded
/// read, the inspector, the limits, the transactions, the outbox and the renderer.
/// </summary>
public sealed class MediaHost : IAsyncDisposable
{
    private MediaHost(ServiceTestHost<MediaDbContext> host, FakeObjectStore store, FakeScanner scanner, FakeCaller caller)
    {
        Host = host;
        Store = store;
        Scanner = scanner;
        Caller = caller;
    }

    public ServiceTestHost<MediaDbContext> Host { get; }

    /// <summary>The bytes, as the store holds them. A test reads them to prove what was and was not written.</summary>
    public FakeObjectStore Store { get; }

    /// <summary>The scanner a test makes clean, infected or unreachable.</summary>
    public FakeScanner Scanner { get; }

    /// <summary>Who the request is from. Set it to an account, or to nobody.</summary>
    public FakeCaller Caller { get; }

    public static async Task<MediaHost> CreateAsync(Action<MediaOptions>? options = null)
    {
        var store = new FakeObjectStore();
        var scanner = new FakeScanner();
        var caller = new FakeCaller();

        var host = await ServiceTestHost<MediaDbContext>.CreateAsync(
            MediaDomain.ServiceName,
            services =>
            {
                MediaDomain.AddMedia(services);

                // At the lifetimes the real registrations use, so the host validates the graph the service runs
                // with (see MediaApiFactory). One instance either way, so a test still reads its counters.
                services.AddScoped<IPrivateObjectStore>(_ => store);
                services.AddScoped<IMalwareScanGateway>(_ => scanner);
                services.AddScoped<PantryCooks.BuildingBlocks.Auth.ICurrentCaller>(_ => caller);
                services.AddSingleton<IObjectContainerInitializer>(new NoContainers());
                if (options is not null)
                {
                    services.Configure(options);
                }
            },
            messaging => messaging.Receive<Contracts.ProcessAssetV1, RecordingProcessAssetHandler>());

        return new MediaHost(host, store, scanner, caller);
    }

    public Task<T> Media<T>(Func<IMediaFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IMediaFacade>()));

    public Task<RenderResult> RenderAsync(Guid assetId, Guid versionId, Guid accountId) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IMediaProcessingFacade>()
            .RenderAsync(assetId, versionId, accountId.ToString(), CancellationToken.None));

    /// <summary>How many assets Media holds in all.</summary>
    public Task<int> AssetCountAsync() => Host.QueryAsync(context => context.MediaAssets.CountAsync());

    /// <summary>How many renditions Media holds in all.</summary>
    public Task<int> RenditionCountAsync() => Host.QueryAsync(context => context.MediaRenditions.CountAsync());

    /// <summary>One asset's stored version, as the rows hold it.</summary>
    public Task<MediaAssetVersion> VersionOfAsync(Guid assetId) =>
        Host.QueryAsync(context => context.MediaAssetVersions.AsNoTracking().SingleAsync(row => row.AssetId == assetId));

    /// <summary>One rendition's bytes as a caller would be served them, through the facade.</summary>
    public async Task<byte[]> ReadRenditionBytesAsync(Guid renditionId)
    {
        var served = await Media(facade => facade.GetRenditionAsync(renditionId, CancellationToken.None));
        Assert.True(served.Succeeded, served.Error?.Code);
        return served.Value!.Bytes;
    }

    /// <summary>
    /// Replaces a stored original behind the service's back, for a test about bytes no decoder will read: the
    /// inspector saw the real file at upload, and what is in storage is what the worker finds.
    /// </summary>
    public Task ReplaceStoredOriginalAsync(string objectKey, byte[] bytes) =>
        Store.PutAsync(
            Domain.Managers.Storage.ObjectKeyGrammar.OriginalsContainer,
            objectKey,
            "image/png",
            bytes,
            CancellationToken.None);

    /// <summary>
    /// Writes the account's erasure tombstone without erasing anything, so a test can stand where a request that was
    /// already in flight finds itself.
    /// </summary>
    public Task TombstoneAsync(Guid accountId) => Host.InScopeAsync(provider =>
        provider.GetRequiredService<Domain.Data.IMediaRepository>()
            .TombstoneAccountAsync(accountId, Host.Clock.UtcNow, CancellationToken.None));

    /// <summary>How many erasure tombstones Media holds.</summary>
    public Task<int> TombstoneCountAsync() => Host.QueryAsync(context => context.MediaAccountErasures.CountAsync());

    /// <summary>Marks an asset rejected, as the worker does when nothing can be made from it.</summary>
    public Task RejectAsync(Guid assetId, string reason) => Host.InScopeAsync(provider =>
        provider.GetRequiredService<Domain.Data.IMediaDataLayer>()
            .RejectAsync(assetId, reason, CancellationToken.None));

    public Task<int> EraseAsync(Guid accountId) => EraseAsync(accountId.ToString());

    /// <summary>Erases as Media's handler for Identity's event does, with whatever the message said.</summary>
    public Task<int> EraseAsync(string accountId) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IMediaErasureFacade>()
            .EraseAccountAsync(accountId, CancellationToken.None));

    /// <summary>Uploads <paramref name="bytes"/> as <paramref name="accountId"/>, through the real facade.</summary>
    /// <param name="ignoreTombstone">
    /// Writes the rows and the bytes as the layers below the tombstone check would, for a test that needs a picture
    /// to arrive during an erasure — the one thing the check itself makes impossible from outside.
    /// </param>
    public Task<OperationResult<MediaAssetServiceModel>> UploadAsync(
        Guid accountId,
        byte[] bytes,
        string purpose = MediaPurposes.RecipePhoto,
        string? declaredMediaType = "image/png",
        string? altText = "A bowl of soup on a wooden table.",
        bool ignoreTombstone = false)
    {
        Caller.AccountId = accountId.ToString();

        if (ignoreTombstone)
        {
            return StoreBehindTheCheckAsync(accountId, bytes, purpose, altText);
        }

        return Media(media => media.UploadAsync(
            new UploadMediaViewModel(purpose, altText, null, null),
            new UploadContent(new MemoryStream(bytes), declaredMediaType, bytes.Length),
            CancellationToken.None));
    }

    /// <summary>Claims an asset for rendering, as the worker does before it decodes anything.</summary>
    public Task<bool> ClaimAsync(Guid assetId, Guid accountId) => Host.InScopeAsync(provider =>
        provider.GetRequiredService<Domain.Data.IMediaDataLayer>()
            .ClaimForRenderAsync(assetId, accountId, CancellationToken.None));

    /// <summary>
    /// The rows and the bytes of one upload, written straight through the repository and the object gateway: the
    /// state a request leaves behind when it passed its tombstone check a moment before the erasure began.
    /// </summary>
    private async Task<OperationResult<MediaAssetServiceModel>> StoreBehindTheCheckAsync(
        Guid accountId, byte[] bytes, string purpose, string? altText)
    {
        var assetId = Guid.CreateVersion7();
        var versionId = Guid.CreateVersion7();
        var key = Domain.Managers.Storage.ObjectKeyGrammar.Original(
            assetId, versionId, Domain.Managers.FileInspection.ImageFormats.Png);

        var planned = new StoredUpload(
            assetId, versionId, Domain.Managers.FileInspection.ImageFormats.Png, "image/png",
            600, 450, bytes.Length, Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), "test", key);

        await Host.InScopeAsync(async provider =>
        {
            await provider.GetRequiredService<Domain.Data.IMediaRepository>().AddAssetAsync(
                accountId,
                new UploadMediaViewModel(purpose, altText, null, null),
                planned,
                Host.Clock.UtcNow,
                CancellationToken.None);
        });

        await Store.PutAsync(
            Domain.Managers.Storage.ObjectKeyGrammar.OriginalsContainer, key, "image/png", bytes, CancellationToken.None);

        return await Media(media => media.GetAsync(assetId, CancellationToken.None));
    }

    /// <summary>Uploads and renders in one go, as the Api and the Worker do between them. The ready asset.</summary>
    public async Task<MediaAssetServiceModel> UploadedAndRenderedAsync(
        Guid accountId, byte[] bytes, string purpose = MediaPurposes.RecipePhoto, string? declaredMediaType = "image/png")
    {
        var uploaded = await UploadAsync(accountId, bytes, purpose, declaredMediaType);
        Assert.True(uploaded.Succeeded, uploaded.Error?.Code);

        var command = await DispatchedCommandAsync(uploaded.Value!.Id);
        Assert.Equal(RenderResult.Rendered, await RenderAsync(command.AssetId, command.AssetVersionId, accountId));

        Caller.AccountId = accountId.ToString();
        var ready = await Media(media => media.GetAsync(uploaded.Value!.Id, CancellationToken.None));
        Assert.True(ready.Succeeded, ready.Error?.Code);
        return ready.Value!;
    }

    /// <summary>
    /// The rendering command the outbox dispatcher sent, read back as the worker would receive it. With no asset
    /// named, there must be exactly one.
    /// </summary>
    public async Task<Contracts.ProcessAssetV1> DispatchedCommandAsync(Guid? assetId = null)
    {
        await Host.DispatchAsync();

        var commands = Host.Published
            .Where(message => message.Destination == Contracts.MediaService.RequestQueue)
            .Select(message => System.Text.Json.JsonSerializer.Deserialize<Contracts.ProcessAssetV1>(
                message.Body, PantryCooks.BuildingBlocks.Messages.MessageEnvelope.JsonOptions)!)
            .ToList();

        return assetId is null
            ? Assert.Single(commands)
            : Assert.Single(commands, command => command.AssetId == assetId);
    }

    /// <summary>
    /// The <c>Media.MediaReady.v1</c> the outbox dispatcher sent for one asset, read back as a consumer would
    /// receive it (RP.1.2).
    /// </summary>
    public async Task<Contracts.MediaReadyV1> PublishedReadyAsync(Guid assetId)
    {
        await Host.DispatchAsync();

        var events = Host.Published
            .Where(message => message.EventType == "Media.MediaReady.v1")
            .Select(message => System.Text.Json.JsonSerializer.Deserialize<Contracts.MediaReadyV1>(
                message.Body, PantryCooks.BuildingBlocks.Messages.MessageEnvelope.JsonOptions)!)
            .ToList();

        return Assert.Single(events, published => published.AssetId == assetId);
    }

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}
