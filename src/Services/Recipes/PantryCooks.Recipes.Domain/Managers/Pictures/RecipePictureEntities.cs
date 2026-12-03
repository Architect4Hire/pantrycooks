namespace PantryCooks.Recipes.Domain.Managers.Pictures;

/// <summary>
/// Media's published facts about one ready picture, kept in the <c>recipes</c> schema as a projection of
/// <c>Media.MediaReady.v1</c> (RP.1.2, <c>.claude/rules/services.md</c>, "Communication").
/// </summary>
/// <remarks>
/// <para>
/// It exists for two reasons. A recipe page's largest element is its photograph, so the markup that reserves its
/// space and names its sources has to be in the recipe's own answer rather than behind a second service's call on
/// the render path (NF-06, <c>.claude/rules/seo-ssr.md</c>). And attaching a picture is checked against it: a
/// recipe can only name an asset Media has said is ready, which is what makes the photo pipeline the only way a
/// picture reaches a recipe.
/// </para>
/// <para>
/// Every field is what Media serves anonymously once an asset is ready — the intrinsic size, the uploader's words
/// about what is visible, and the credit the photographer is owed. It is published content, not private, but it is
/// still an account's own words about an account's own photograph, so the row carries
/// <see cref="OwnerAccountId"/> and the account's deletion takes it (PC-101,
/// <c>Managers/DataRights/RecipesAccountData.cs</c>). Without that key a photographer who deleted their account
/// would still be credited on a live recipe page.
/// </para>
/// <para>
/// A projection applies an event only when it is newer than what it holds
/// (<c>.claude/rules/messaging.md</c>, "Consuming"), which <see cref="ObservedAt"/> is for.
/// </para>
/// </remarks>
public sealed class RecipePicture
{
    /// <summary>Media's asset id, which is the key: a recipe names this.</summary>
    public Guid AssetId { get; set; }

    /// <summary>Media's version of the asset that was rendered.</summary>
    public Guid AssetVersionId { get; set; }

    /// <summary>
    /// The account that uploaded it, as Media's event names it. Here so the account's deletion can find these rows
    /// and the recipes that show them (PC-101); never read to decide who may see a picture, because a ready picture
    /// is public.
    /// </summary>
    /// <remarks>
    /// Deliberately <em>not</em> <c>IAccountOwned</c>, for the reason Media's own assets are not (PC-88): a global
    /// query filter on the caller's account would hide every photograph from every anonymous recipe page.
    /// </remarks>
    public Guid OwnerAccountId { get; set; }

    /// <summary>
    /// What it was uploaded for, as Media recorded it (<c>recipe-photo</c>, <c>review-photo</c>,
    /// <c>profile-photo</c>). A recipe shows only a <c>recipe-photo</c>.
    /// </summary>
    public string Purpose { get; set; } = string.Empty;

    /// <summary>The oriented original's width: the intrinsic size a page lays out against.</summary>
    public int Width { get; set; }

    public int Height { get; set; }

    /// <summary>What is visible in it, in the uploader's own words, or null when they said nothing.</summary>
    public string? AltText { get; set; }

    public string? RightsHolder { get; set; }

    public string? Attribution { get; set; }

    /// <summary>When Media wrote its renditions.</summary>
    public DateTimeOffset ReadyAt { get; set; }

    /// <summary>The <c>OccurredAt</c> of the event this row was last written from: an older one is ignored.</summary>
    public DateTimeOffset ObservedAt { get; set; }

    public ICollection<RecipePictureRendition> Renditions { get; } = [];
}

/// <summary>
/// One responsive rendition of a <see cref="RecipePicture"/>, as Media published it. Recipes stores no bytes and
/// serves none: the URL is built from Media's own route (<c>MediaRoutes.RenditionUrl</c>).
/// </summary>
public sealed class RecipePictureRendition
{
    /// <summary>Media's rendition id, which its URL is built from.</summary>
    public Guid Id { get; set; }

    public Guid AssetId { get; set; }

    /// <summary><c>avif</c>, <c>webp</c> or <c>jpeg</c>, as Media named it.</summary>
    public string Format { get; set; } = string.Empty;

    public string MediaType { get; set; } = string.Empty;

    /// <summary>The <c>srcset</c> width descriptor.</summary>
    public int Width { get; set; }

    /// <summary>Written out so a page can reserve the space before the bytes arrive (NF-06).</summary>
    public int Height { get; set; }

    public long ByteSize { get; set; }
}

/// <summary>
/// That an account's pictures have been erased from this projection (PC-101). Written when Identity's
/// <c>AccountDeletionRequested</c> arrives, kept afterwards, and read before anything of that account is projected
/// again.
/// </summary>
/// <remarks>
/// <para>
/// Without it the erasure races the messages already in flight. Media publishes <c>MediaReady</c> from its worker,
/// and Identity's deletion reaches Recipes and Media independently, so a picture of the deleted account can be
/// delivered to Recipes after Recipes has swept — and would be projected back, credit line and all, after Identity
/// had been told Recipes was finished.
/// </para>
/// <para>
/// So this row is the answer to "may anything of this account still be projected?", and it is never removed. An
/// account id is never reused, so a tombstone cannot wrongly refuse a later account. It holds the opaque id and an
/// instant: nothing about the person, and nothing about the pictures.
/// </para>
/// </remarks>
public sealed class RecipeAccountErasure
{
    public Guid AccountId { get; set; }

    public DateTimeOffset ErasedAt { get; set; }
}
