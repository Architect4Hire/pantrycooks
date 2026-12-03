using Microsoft.Extensions.Options;

namespace PantryCooks.Catalog.Domain.Managers.Reference;

/// <summary>
/// The catalogue's configuration (section <c>Catalog</c>): which locales it serves (NF-12). A locale is supported once
/// its words are in <see cref="CatalogVocabulary"/> and it is named here; <c>en-US</c> alone at launch.
/// </summary>
public sealed class CatalogOptions
{
    public const string SectionName = "Catalog";

    public List<string> Locales { get; set; } = [];

    /// <summary>The configured locales, or the default alone when none is configured.</summary>
    public IReadOnlyList<string> SupportedLocales => Locales.Count == 0 ? [CatalogVocabulary.DefaultLocale] : Locales;
}

/// <summary>Refuses a configured locale the vocabularies have no words for, and a list without the default.</summary>
internal sealed class CatalogOptionsValidator : IValidateOptions<CatalogOptions>
{
    public ValidateOptionsResult Validate(string? name, CatalogOptions options)
    {
        var locales = options.SupportedLocales;
        if (!locales.Contains(CatalogVocabulary.DefaultLocale, StringComparer.Ordinal))
        {
            return ValidateOptionsResult.Fail($"Catalog:Locales must include {CatalogVocabulary.DefaultLocale}.");
        }

        var wordless = locales.Where(locale => !CatalogVocabulary.LocalesWithWords.Contains(locale, StringComparer.Ordinal)).ToList();
        return wordless.Count > 0
            ? ValidateOptionsResult.Fail($"Catalog:Locales names {string.Join(", ", wordless)}, which the catalogue's vocabularies have no words for.")
            : ValidateOptionsResult.Success;
    }
}
