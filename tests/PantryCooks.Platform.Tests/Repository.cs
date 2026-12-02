using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace PantryCooks.Platform.Tests;

/// <summary>
/// The repository on disk, as the shape tests read it.
/// </summary>
internal static class Repository
{
    /// <summary>
    /// The repository root, found from this file's own compile-time path so it is the same directory whatever
    /// the build output path is (a live <c>aspire run</c> holds the default one open, so tests are often built
    /// elsewhere).
    /// </summary>
    public static DirectoryInfo Root { get; } = FindRoot();

    public const string SolutionFileName = "PantryCooks.slnx";

    /// <summary>Every project in the repository, by its path relative to the root with forward slashes.</summary>
    public static IReadOnlyList<Project> Projects { get; } = Root
        .EnumerateFiles("*.csproj", SearchOption.AllDirectories)
        .Where(file => !IsUnderIgnoredDirectory(file))
        .Select(Project.Load)
        .OrderBy(project => project.RelativePath, StringComparer.Ordinal)
        .ToList();

    public static string RelativePath(FileSystemInfo entry) =>
        Path.GetRelativePath(Root.FullName, entry.FullName).Replace(Path.DirectorySeparatorChar, '/');

    public static string Read(string relativePath) => File.ReadAllText(Path.Combine(Root.FullName, relativePath));

    /// <summary>Files anywhere in the repository matching a glob-free search pattern, ignoring build output.</summary>
    public static IEnumerable<FileInfo> Files(string searchPattern) => Root
        .EnumerateFiles(searchPattern, SearchOption.AllDirectories)
        .Where(file => !IsUnderIgnoredDirectory(file));

    private static bool IsUnderIgnoredDirectory(FileInfo file)
    {
        var relative = RelativePath(file);
        return relative.Contains("/bin/", StringComparison.Ordinal)
            || relative.Contains("/obj/", StringComparison.Ordinal)
            || relative.StartsWith("src/web/node_modules/", StringComparison.Ordinal)
            || relative.StartsWith("src/web/dist/", StringComparison.Ordinal)
            || relative.StartsWith("src/web/.angular/", StringComparison.Ordinal);
    }

    private static DirectoryInfo FindRoot([CallerFilePath] string sourcePath = "")
    {
        foreach (var start in new[] { Path.GetDirectoryName(sourcePath), AppContext.BaseDirectory })
        {
            for (var directory = start is null ? null : new DirectoryInfo(start);
                 directory is not null;
                 directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, SolutionFileName)))
                {
                    return directory;
                }
            }
        }

        throw new InvalidOperationException($"Could not find {SolutionFileName} above '{sourcePath}'.");
    }

    internal sealed record Project(string RelativePath, string Name, XDocument Document)
    {
        public static Project Load(FileInfo file) => new(
            Repository.RelativePath(file),
            Path.GetFileNameWithoutExtension(file.Name),
            XDocument.Load(file.FullName));

        public FileInfo File => new(Path.Combine(Repository.Root.FullName, RelativePath));

        /// <summary>The names of the projects this one references.</summary>
        public IReadOnlyList<string> ReferencedProjects => Document
            .Descendants("ProjectReference")
            .Select(reference => reference.Attribute("Include")?.Value ?? string.Empty)
            .Where(include => include.Length > 0)
            .Select(include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/')))
            .ToList();

        public string? Property(string name) => Document
            .Descendants(name)
            .Select(element => element.Value)
            .FirstOrDefault();
    }
}
