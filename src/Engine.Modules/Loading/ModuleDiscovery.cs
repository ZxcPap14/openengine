namespace OpenEngine.Modules.Loading;

/// <summary>Finds modules on disk. A module is a folder with <c>module.json</c> and its assembly.</summary>
public static class ModuleDiscovery
{
    /// <summary>Enumerates manifests under <paramref name="root"/> in a stable order.</summary>
    public static IReadOnlyList<ModuleSource> FromDirectory(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        if (!Directory.Exists(root))
        {
            throw new ModuleLoadException($"Module directory '{root}' does not exist.");
        }

        var sources = new List<ModuleSource>();
        foreach (var manifestPath in Directory.EnumerateFiles(root, "module.json", SearchOption.AllDirectories)
                     .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            var manifest = ModuleManifestReader.ReadFile(manifestPath);
            var directory = Path.GetDirectoryName(manifestPath)!;
            sources.Add(new ModuleSource
            {
                Manifest = manifest,
                AssemblyPath = Path.Combine(directory, manifest.Assembly),
            });
        }

        return sources;
    }
}
