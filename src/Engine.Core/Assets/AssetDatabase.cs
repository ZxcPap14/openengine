namespace OpenEngine.Core.Assets;

/// <summary>One source file in the assets folder: identity, location and content hashes.</summary>
/// <param name="Id">GUID from the `.meta` file; stable across scans and machines.</param>
/// <param name="Path">Path relative to the assets root, with directory separators.</param>
/// <param name="SourceHash">Hash of the source bytes; a change here means a re-import.</param>
/// <param name="MetaHash">Hash of the `.meta` bytes; a change here means a re-import too.</param>
public sealed record AssetEntry(Guid Id, string Path, ulong SourceHash, ulong MetaHash);

/// <summary>
/// Scans the assets folder and keeps every source paired with a `.meta` file: the database
/// "GUID → path, settings, hash" the design calls for, stored as files instead of a catalog.
/// </summary>
/// <remarks>
/// <para>
/// The scan is the whole pipeline's source of truth. A file without a `.meta` gets one with a
/// fresh GUID, written immediately — the identity must survive even if the process dies before
/// an import. A deleted source disappears from the scan; its `.meta` is left on disk so an undo
/// or a sync conflict can bring the asset back with the same GUID. A renamed source without its
/// `.meta` is a new asset: v1 has no identity tracking beyond the pair, stated in the docs.
/// </para>
/// <para>
/// Re-import decisions combine the source hash and the meta hash, never file times — the design
/// rule — so a checkout or a touch cannot force rebuilds.
/// </para>
/// </remarks>
public sealed class AssetDatabase
{
    private readonly string _root;
    private List<AssetEntry> _entries = [];

    /// <summary>Creates a database over an assets folder; the folder is created if missing.</summary>
    public AssetDatabase(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        _root = root;
        Directory.CreateDirectory(root);
    }

    /// <summary>The assets root folder.</summary>
    public string Root => _root;

    /// <summary>Number of assets found by the last scan.</summary>
    public int Count { get; private set; }

    /// <summary>Scans the folder, creating `.meta` files for new sources; returns all entries.</summary>
    public IReadOnlyList<AssetEntry> Scan()
    {
        var entries = new List<AssetEntry>();
        foreach (var path in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var metaPath = path + ".meta";
            AssetMeta meta;
            if (File.Exists(metaPath))
            {
                meta = AssetMeta.ReadFile(metaPath);
            }
            else
            {
                meta = new AssetMeta(Guid.NewGuid(), ImporterOf(path));
                meta.WriteFile(metaPath);
            }

            var relative = Path.GetRelativePath(_root, path);
            entries.Add(new AssetEntry(meta.Id, relative, AssetHash.ComputeFile(path), AssetHash.ComputeFile(metaPath)));
        }

        entries.Sort((left, right) => string.Compare(left.Path, right.Path, StringComparison.OrdinalIgnoreCase));
        _entries = entries;
        Count = entries.Count;
        return entries;
    }

    /// <summary>The entries of the last scan.</summary>
    public IReadOnlyList<AssetEntry> Entries => _entries;

    /// <summary>Finds the entry with the given id from the last scan; null when it is gone.</summary>
    public AssetEntry? Find(Guid id)
    {
        foreach (var entry in _entries)
        {
            if (entry.Id == id)
            {
                return entry;
            }
        }

        return null;
    }

    private static string ImporterOf(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        return extension switch
        {
            ".bmp" => "texture",
            ".wav" => "sound",
            ".ttf" => "font",
            ".txt" => "text",
            ".scene" => "text",
            _ => "raw",
        };
    }
}
