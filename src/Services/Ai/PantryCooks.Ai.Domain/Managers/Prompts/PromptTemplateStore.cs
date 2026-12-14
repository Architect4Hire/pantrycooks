using System.Reflection;
using System.Text;

namespace PantryCooks.Ai.Domain.Managers.Prompts;

/// <summary>Every validated prompt template the host loaded, looked up by identity.</summary>
/// <remarks>
/// The store holds more than one version of an id at once. New work takes <see cref="Get(string)"/> and gets the
/// highest; anything reproducing or explaining a stored answer takes
/// <see cref="Get(string, PromptTemplateVersion)"/> and gets the exact body that produced it. Without that, the
/// template version recorded against a task would name a prompt nothing could produce again as soon as the template
/// was bumped.
/// </remarks>
public interface IPromptTemplateStore
{
    /// <summary>Every template, every version.</summary>
    IReadOnlyCollection<PromptTemplate> All { get; }

    /// <summary>The highest version of <paramref name="id"/>.</summary>
    /// <exception cref="PromptTemplateException">No template has that id.</exception>
    PromptTemplate Get(string id);

    /// <summary>One exact version of <paramref name="id"/>.</summary>
    /// <exception cref="PromptTemplateException">That id and version are not loaded.</exception>
    PromptTemplate Get(string id, PromptTemplateVersion version);
}

/// <summary>The templates compiled into one or more assemblies as embedded resources, parsed and validated once.</summary>
/// <remarks>
/// <para>
/// Embedded rather than read from a directory, so "a template cannot reach a secret or an arbitrary file" is a
/// property of the design rather than a rule to enforce: there is no path to traverse and no ambient read. It also
/// means a prompt cannot drift from the code whose output schema it promises, because the two ship in one assembly.
/// </para>
/// <para>
/// Loading happens during service registration, not on first use. A malformed template is then a startup failure —
/// the host refuses to come up — rather than an exception a cook discovers mid-request.
/// </para>
/// <para>
/// A template's folder is free: it is found by the <see cref="PromptTemplateFile.Extension"/> suffix, so prompts live
/// beside the capability that owns them and this loader never learns about capabilities.
/// </para>
/// </remarks>
public sealed class EmbeddedPromptTemplateStore : IPromptTemplateStore
{
    /// <summary>Versions of one id, ordered highest first.</summary>
    private readonly Dictionary<string, PromptTemplate[]> byId;

    private EmbeddedPromptTemplateStore(Dictionary<string, PromptTemplate[]> byId)
    {
        this.byId = byId;
        All = [.. byId.Values.SelectMany(versions => versions)];
    }

    public IReadOnlyCollection<PromptTemplate> All { get; }

    /// <summary>Parses and validates every prompt resource in <paramref name="assemblies"/>.</summary>
    /// <exception cref="PromptTemplateException">
    /// A template is malformed or mis-declared, or two files claim the same id and version.
    /// </exception>
    public static EmbeddedPromptTemplateStore Load(params Assembly[] assemblies) => Load(static _ => true, assemblies);

    /// <summary>Parses and validates the prompt resources <paramref name="resourceFilter"/> accepts.</summary>
    /// <param name="resourceFilter">
    /// Which resource names to consider, on top of the <see cref="PromptTemplateFile.Extension"/> suffix. An assembly
    /// holding several independent sets — a test assembly with deliberately broken templates beside sound ones, most
    /// obviously — needs to load one set without the others.
    /// </param>
    /// <param name="assemblies">The assemblies to read.</param>
    /// <exception cref="PromptTemplateException">
    /// A template is malformed or mis-declared, or two files claim the same id and version.
    /// </exception>
    public static EmbeddedPromptTemplateStore Load(Func<string, bool> resourceFilter, params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(resourceFilter);
        ArgumentNullException.ThrowIfNull(assemblies);

        var loaded = new List<PromptTemplate>();
        var origins = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var assembly in assemblies)
        {
            foreach (var resourceName in assembly.GetManifestResourceNames())
            {
                if (!resourceName.EndsWith(PromptTemplateFile.Extension, StringComparison.Ordinal)
                    || !resourceFilter(resourceName))
                {
                    continue;
                }

                var template = PromptTemplateFile.Parse(resourceName, Read(assembly, resourceName));

                if (!origins.TryAdd(template.Identity, resourceName))
                {
                    throw new PromptTemplateException(
                        template.Identity,
                        $"declared by two resources: '{origins[template.Identity]}' and '{resourceName}'. A version "
                        + "is published once; a changed body needs a new version.");
                }

                loaded.Add(template);
            }
        }

        var byId = loaded
            .GroupBy(template => template.Id, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.OrderByDescending(template => template.Version).ToArray(),
                StringComparer.Ordinal);

        return new EmbeddedPromptTemplateStore(byId);
    }

    public PromptTemplate Get(string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        return byId.TryGetValue(id, out var versions)
            ? versions[0]
            : throw new PromptTemplateException(id, "no template with that id is loaded.");
    }

    public PromptTemplate Get(string id, PromptTemplateVersion version)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        if (!byId.TryGetValue(id, out var versions))
        {
            throw new PromptTemplateException(id, "no template with that id is loaded.");
        }

        return Array.Find(versions, template => template.Version == version)
            ?? throw new PromptTemplateException(
                $"{id}-{version}",
                "that version is not loaded. Available: "
                + string.Join(", ", versions.Select(template => template.Version)) + ".");
    }

    private static string Read(Assembly assembly, string resourceName)
    {
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new PromptTemplateException(resourceName, "the embedded resource could not be opened.");

        // detectEncodingFromByteOrderMarks strips a BOM, which would otherwise become the body's first character and
        // change its checksum depending on which editor last saved the file.
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

        return reader.ReadToEnd();
    }
}
