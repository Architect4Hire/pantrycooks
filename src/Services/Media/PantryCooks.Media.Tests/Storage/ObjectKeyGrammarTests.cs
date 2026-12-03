using PantryCooks.Media.Domain.Managers.FileInspection;
using PantryCooks.Media.Domain.Managers.Storage;

namespace PantryCooks.Media.Tests.Storage;

/// <summary>
/// The grammar every object key comes from (<c>.claude/rules/media.md</c>). What it refuses is the point: a key is
/// made of server identifiers, so traversal, an absolute path, a caller's file name and an overlong name are not
/// things to sanitise but things the store cannot be asked for.
/// </summary>
public class ObjectKeyGrammarTests
{
    private static readonly Guid Asset = Guid.Parse("0193a6c0-1111-7000-8000-000000000001");

    private static readonly Guid Version = Guid.Parse("0193a6c0-2222-7000-8000-000000000002");

    [Fact]
    public void An_originals_key_is_sharded_by_the_asset_and_names_the_version()
    {
        var key = ObjectKeyGrammar.Original(Asset, Version, ImageFormats.Jpeg);

        Assert.Equal("01/0193a6c0111170008000000000000001/0193a6c0222270008000000000000002/original.jpg", key);
        Assert.True(ObjectKeyGrammar.IsWellFormed(key));
    }

    [Fact]
    public void A_rendition_key_names_its_width_and_format()
    {
        var key = ObjectKeyGrammar.Rendition(Asset, Version, ImageFormats.Avif, 640);

        Assert.EndsWith("/640.avif", key, StringComparison.Ordinal);
        Assert.True(ObjectKeyGrammar.IsWellFormed(key));
    }

    [Fact]
    public void Every_formats_key_is_well_formed()
    {
        foreach (var format in ImageFormats.Accepted.Concat(ImageFormats.Renditions).Distinct())
        {
            Assert.True(ObjectKeyGrammar.IsWellFormed(ObjectKeyGrammar.Original(Asset, Version, format)), format);
            Assert.True(ObjectKeyGrammar.IsWellFormed(ObjectKeyGrammar.Rendition(Asset, Version, format, 320)), format);
        }
    }

    [Fact]
    public void An_assets_prefix_covers_its_own_objects_and_ends_at_them()
    {
        var prefix = ObjectKeyGrammar.AssetPrefix(Asset);

        Assert.True(ObjectKeyGrammar.IsWellFormedAssetPrefix(prefix));
        Assert.StartsWith(prefix, ObjectKeyGrammar.Original(Asset, Version, ImageFormats.Png), StringComparison.Ordinal);
        Assert.StartsWith(prefix, ObjectKeyGrammar.Rendition(Asset, Version, ImageFormats.WebP, 960), StringComparison.Ordinal);

        // Ends with the separator, so it cannot reach an asset whose id merely starts the same way.
        Assert.EndsWith("/", prefix, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("../../etc/passwd")]
    [InlineData("/01/0193a6c0111170008000000000000001/0193a6c0222270008000000000000002/original.jpg")]
    [InlineData("01/0193a6c0111170008000000000000001/0193a6c0222270008000000000000002/../original.jpg")]
    [InlineData("01/0193a6c0111170008000000000000001/0193a6c0222270008000000000000002/original.jpg/extra")]
    [InlineData("01/0193a6c0111170008000000000000001/0193a6c0222270008000000000000002/original.exe")]
    [InlineData("01/0193a6c0111170008000000000000001/0193a6c0222270008000000000000002/my holiday.jpg")]
    [InlineData("01/0193A6C0111170008000000000000001/0193a6c0222270008000000000000002/original.jpg")]
    [InlineData("01/0193a6c0111170008000000000000001/original.jpg")]
    [InlineData("01/0193a6c0111170008000000000000001/0193a6c0222270008000000000000002/0.jpg")]
    [InlineData("01/0193a6c0111170008000000000000001/0193a6c0222270008000000000000002/999999.jpg")]
    public void A_key_the_grammar_did_not_produce_is_refused(string? key) =>
        Assert.False(ObjectKeyGrammar.IsWellFormed(key));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("01/")]
    [InlineData("01/0193a6c0111170008000000000000001")]
    [InlineData("../")]
    public void A_prefix_the_grammar_did_not_produce_is_refused(string? prefix) =>
        Assert.False(ObjectKeyGrammar.IsWellFormedAssetPrefix(prefix));

    [Theory]
    [InlineData("media-originals", true)]
    [InlineData("media-renditions", true)]
    [InlineData("recipes-imports", false)]
    [InlineData("$root", false)]
    [InlineData("", false)]
    public void Only_medias_own_containers_are_its(string container, bool own) =>
        Assert.Equal(own, ObjectKeyGrammar.IsOwnContainer(container));

    [Fact]
    public void A_format_media_does_not_store_has_no_key()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ObjectKeyGrammar.Original(Asset, Version, "tiff"));
        Assert.Throws<ArgumentOutOfRangeException>(() => ObjectKeyGrammar.Rendition(Asset, Version, "svg", 320));
    }
}
