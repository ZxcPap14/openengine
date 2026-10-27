using System.Buffers.Binary;
using System.Text;
using OpenEngine.Contracts.Audio;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Core.Localization;

namespace OpenEngine.Core.Assets;

/// <summary>
/// The game's view of its content: textures, sounds, fonts and data files by asset name.
/// Works the same way in a source checkout (imports <c>Assets/</c> into <c>Library/</c> on the
/// fly) and in a built game (reads the prepared <c>Content/</c> folder) — one code path for both.
/// </summary>
/// <remarks>
/// Asset names are the source paths relative to <c>Assets/</c> — <c>"atlas.bmp"</c>,
/// <c>"sounds/jump.wav"</c>. In content mode the name maps to the file the builder laid out
/// (imported assets get the artifact extension: <c>atlas.oimp</c>, <c>jump.osnd</c>; raw files
/// keep theirs).
/// </remarks>
public sealed class GameContent
{
    private readonly string _root;
    private readonly bool _contentMode;
    private readonly AssetDatabase? _database;
    private readonly AssetLibrary? _library;
    private readonly IGraphicsDevice? _device;
    private readonly Dictionary<string, byte[]> _files = [];

    private GameContent(string root, bool contentMode, AssetDatabase? database, AssetLibrary? library, IGraphicsDevice? device)
    {
        _root = root;
        _contentMode = contentMode;
        _database = database;
        _library = library;
        _device = device;
    }

    /// <summary>Opens the content of a game directory: <c>Content/</c> when built, the asset pipeline when not.</summary>
    public static GameContent Open(string gameDirectory, IGraphicsDevice device)
    {
        ArgumentException.ThrowIfNullOrEmpty(gameDirectory);
        ArgumentNullException.ThrowIfNull(device);

        var content = Path.Combine(gameDirectory, "Content");
        if (Directory.Exists(content))
        {
            return new GameContent(content, contentMode: true, null, null, device);
        }

        var assets = Path.Combine(gameDirectory, "Assets");
        if (!Directory.Exists(assets))
        {
            throw new DirectoryNotFoundException(
                $"'{gameDirectory}' has neither a built 'Content' nor an 'Assets' folder; nothing to load.");
        }

        var database = new AssetDatabase(assets);
        database.Scan();
        var library = new AssetLibrary(Path.Combine(gameDirectory, "Library"), device);
        library.ImportAll(database, StandardImporters());
        return new GameContent(gameDirectory, contentMode: false, database, library, device);
    }

    /// <summary>True when loading from a built <c>Content/</c> folder, false when importing on the fly.</summary>
    public bool IsBuilt => _contentMode;

    /// <summary>The on-disk path of a named asset: the built Content file or the source asset.</summary>
    /// <remarks>Watched sources (hot-reloaded scripts) need the real path, not the cached bytes.</remarks>
    public string PathOf(string assetPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(assetPath);
        return _contentMode
            ? Path.Combine(_root, ContentFileName(assetPath))
            : Path.Combine(_database!.Root, assetPath);
    }

    /// <summary>The importer set every game and the builder agree on.</summary>
    public static IReadOnlyDictionary<string, IAssetImporter> StandardImporters() => new Dictionary<string, IAssetImporter>
    {
        ["texture"] = new TextureBmpImporter(),
        ["sound"] = new SoundWavImporter(),
        ["font"] = new RawCopyImporter("font"),
        ["text"] = new RawCopyImporter("text"),
        ["raw"] = new RawCopyImporter("raw"),
    };

    /// <summary>The file name the built content folder uses for an asset with the given source path.</summary>
    public static string ContentFileName(string assetPath)
    {
        var extension = Path.GetExtension(assetPath).ToLowerInvariant();
        return extension switch
        {
            ".bmp" => Path.ChangeExtension(assetPath, ".oimp"),
            ".wav" => Path.ChangeExtension(assetPath, ".osnd"),
            _ => assetPath,
        };
    }

    /// <summary>Loads a texture asset, from the built artifact or through the pipeline.</summary>
    public TextureHandle Texture(string assetPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(assetPath);
        if (_contentMode)
        {
            var (width, height, pixels) = AssetLibrary.ReadTextureArtifact(Path.Combine(_root, ContentFileName(assetPath)));
            return Device().CreateTexture(width, height, pixels);
        }

        var entry = Entry(assetPath);
        return Library().LoadTexture(_database!, entry.Id);
    }

    /// <summary>Loads a sound asset into the device, cached per device and name.</summary>
    public SoundHandle Sound(string assetPath, IAudioDevice device)
    {
        ArgumentException.ThrowIfNullOrEmpty(assetPath);
        ArgumentNullException.ThrowIfNull(device);
        if (_contentMode)
        {
            var (channels, sampleRate, samples) = AssetLibrary.ReadSoundArtifact(Path.Combine(_root, ContentFileName(assetPath)));
            return device.CreateSound(samples, channels, sampleRate);
        }

        var entry = Entry(assetPath);
        return Library().LoadSound(device, _database!, entry.Id);
    }

    /// <summary>Loads a raw file: fonts, scenes, any data the game reads verbatim.</summary>
    public byte[] File(string assetPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(assetPath);
        if (_files.TryGetValue(assetPath, out var cached))
        {
            return cached;
        }

        var bytes = _contentMode
            ? System.IO.File.ReadAllBytes(Path.Combine(_root, ContentFileName(assetPath)))
            : System.IO.File.ReadAllBytes(Path.Combine(_database!.Root, assetPath));
        _files[assetPath] = bytes;
        return bytes;
    }

    /// <summary>Loads a string table asset with the given default locale.</summary>
    public StringTable Strings(string assetPath, int defaultLocale)
    {
        var table = new StringTable(defaultLocale);
        using var stream = new MemoryStream(File(assetPath), writable: false);
        StringTableFile.Load(stream, table);
        return table;
    }

    private AssetEntry Entry(string assetPath)
    {
        var entry = _database!.Entries.FirstOrDefault(candidate =>
            string.Equals(candidate.Path, assetPath, StringComparison.OrdinalIgnoreCase));
        return entry ?? throw new FileNotFoundException($"Asset '{assetPath}' is not in the database.", assetPath);
    }

    private AssetLibrary Library()
    {
        if (_library is null || _device is null)
        {
            throw new InvalidOperationException("This content has no pipeline bound to a device.");
        }

        return _library;
    }

    private IGraphicsDevice Device() => _device ?? throw new InvalidOperationException("This content has no device bound.");
}
