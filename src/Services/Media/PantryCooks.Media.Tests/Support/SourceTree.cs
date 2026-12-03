using System.Runtime.CompilerServices;

namespace PantryCooks.Media.Tests.Support;

/// <summary>
/// Media's own source on disk, for the two guards that are about what the code says rather than what it does: the
/// object-store boundary and the upload route's limits.
/// </summary>
internal static class SourceTree
{
    /// <summary>
    /// The repository root, found from this file's own compile-time path, so it is the same directory whatever the
    /// build output path is (a live <c>aspire run</c> holds the default one open).
    /// </summary>
    public static DirectoryInfo Root { get; } = FindRoot();

    public static DirectoryInfo MediaService { get; } =
        new(Path.Combine(Root.FullName, "src", "Services", "Media"));

    public static string Read(string relativePath) =>
        File.ReadAllText(Path.Combine(Root.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>Every C# file of the Media service, build output left out.</summary>
    public static IEnumerable<FileInfo> MediaSources() => MediaService
        .EnumerateFiles("*.cs", SearchOption.AllDirectories)
        .Where(file => !Relative(file).Contains("/bin/", StringComparison.Ordinal)
            && !Relative(file).Contains("/obj/", StringComparison.Ordinal)
            && !Relative(file).Contains("/Migrations/", StringComparison.Ordinal));

    public static string Relative(FileSystemInfo entry) =>
        Path.GetRelativePath(Root.FullName, entry.FullName).Replace(Path.DirectorySeparatorChar, '/');

    private static DirectoryInfo FindRoot([CallerFilePath] string sourcePath = "")
    {
        foreach (var start in new[] { Path.GetDirectoryName(sourcePath), AppContext.BaseDirectory })
        {
            for (var directory = start is null ? null : new DirectoryInfo(start);
                 directory is not null;
                 directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "PantryCooks.slnx")))
                {
                    return directory;
                }
            }
        }

        throw new InvalidOperationException("The repository root could not be found from the test assembly.");
    }
}
