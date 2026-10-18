namespace OpenEngine.Benchmarks;

/// <summary>Locates the repository root so the runner works from any build output folder.</summary>
internal static class RepoLayout
{
    /// <summary>Walks up from the executable until <c>OpenEngine.sln</c> is found.</summary>
    /// <returns>Absolute path of the repository root.</returns>
    /// <exception cref="InvalidOperationException">No root found.</exception>
    public static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "OpenEngine.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Cannot find OpenEngine.sln above {AppContext.BaseDirectory}.");
    }
}
