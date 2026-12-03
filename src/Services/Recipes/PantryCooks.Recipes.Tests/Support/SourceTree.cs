using System.Runtime.CompilerServices;

namespace PantryCooks.Recipes.Tests.Support;

/// <summary>
/// The repository's own files on disk, for the guards that are about what the configuration says rather than what
/// the code does (the gateway's route table).
/// </summary>
internal static class SourceTree
{
    /// <summary>
    /// The repository root, found from this file's own compile-time path, so it is the same directory whatever the
    /// build output path is (a live <c>aspire run</c> holds the default one open).
    /// </summary>
    public static DirectoryInfo Root { get; } = FindRoot();

    public static string Read(string relativePath) =>
        File.ReadAllText(Path.Combine(Root.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar)));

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
