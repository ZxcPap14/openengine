using System.Text.Json;
using OpenEngine.Contracts.Modules;
using OpenEngine.Modules.Loading;
using Xunit;

namespace OpenEngine.Modules.Tests;

/// <summary>
/// A module.json pins the contracts hash it was built against, and the sample manifests are
/// written by hand: after a contract change the sample stops loading with apiHash.mismatch.
/// </summary>
public sealed class SampleModuleManifestTests
{
    private static readonly string[] BuildOutputs = ["bin", "obj", "dist", "artifacts", "modules"];

    [Fact]
    public void Sample_module_manifests_name_the_current_contracts_hash()
    {
        var hash = ApiSurfaceHash.Compute(typeof(IEngineModule).Assembly);
        var manifests = Directory.GetFiles(RepositoryRoot(), "module.json", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(path))
            .ToArray();

        Assert.NotEmpty(manifests);

        foreach (var manifest in manifests)
        {
            using var document = JsonDocument.Parse(
                File.ReadAllText(manifest),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var apiHash = document.RootElement.TryGetProperty("apiHash", out var value) ? value.GetString() : null;

            Assert.True(
                string.Equals(apiHash, hash, StringComparison.OrdinalIgnoreCase),
                $"{Path.GetRelativePath(RepositoryRoot(), manifest)} pins apiHash {apiHash}, but the contracts hash is {hash}.");
        }
    }

    private static bool IsBuildOutput(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(BuildOutputs.Contains);

    private static string RepositoryRoot()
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
}
