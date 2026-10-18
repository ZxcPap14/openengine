namespace OpenEngine.Modules.Tests;

/// <summary>Locates repository paths from the test output folder.</summary>
internal static class TestEnvironment
{
    /// <summary>Repository root, found by walking up to <c>OpenEngine.sln</c>.</summary>
    public static string RepoRoot { get; } = FindRepoRoot();

    /// <summary>Built fixture assembly; the tests copy it into temporary module folders.</summary>
    public static string FixtureAssembly { get; } = FindFixtureAssembly();

    private static string FindRepoRoot()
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

        throw new InvalidOperationException($"OpenEngine.sln was not found above '{AppContext.BaseDirectory}'.");
    }

    private static string FindFixtureAssembly()
    {
        var artifacts = Path.Combine(RepoRoot, "artifacts");
        if (!Directory.Exists(artifacts))
        {
            throw new InvalidOperationException($"Artifacts folder '{artifacts}' does not exist. Build the solution first.");
        }

        var path = Directory
            .EnumerateFiles(artifacts, "Fixture.Good.dll", SearchOption.AllDirectories)
            .FirstOrDefault();

        return path ?? throw new InvalidOperationException(
            "Fixture.Good.dll was not found under artifacts. The fixture project must be built before tests.");
    }
}
