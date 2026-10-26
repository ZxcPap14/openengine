using System.Buffers.Binary;
using OpenEngine.Contracts.Audio;
using OpenEngine.Contracts.Graphics;

namespace OpenEngine.Core.Assets;

/// <summary>Result of one import pass: what was built and what the cache already held.</summary>
/// <param name="Imported">Sources imported this pass.</param>
/// <param name="CacheHits">Sources skipped because the hashed artifact already existed.</param>
public readonly record struct ImportReport(int Imported, int CacheHits);

/// <summary>
/// The import cache and the runtime's way in: sources become hashed artifacts in
/// <c>Library/imports/{guid}/{hash}.bin</c>, and textures load from those artifacts.
/// </summary>
/// <remarks>
/// <para>
/// An artifact file is named by the combined source and meta hash, so a rebuild is decided by
/// content, never by file times — the design's rule. Old artifacts are left in place: the cache
/// folder is disposable, and deleting stale files is a cleanup job, not a pipeline step.
/// </para>
/// <para>
/// The artifact format is four ASCII bytes, a version, width, height and RGBA bytes — readable
/// by hand, trivial to validate, and independent of the source format.
/// </para>
/// </remarks>
public sealed class AssetLibrary
{
    private const string ArtifactMagic = "OIMP";
    private static readonly byte[] TextureMagicBytes = "OIMP"u8.ToArray();
    private static readonly byte[] SoundMagicBytes = "OSND"u8.ToArray();
    private const int ArtifactVersion = 1;
    private readonly string _libraryRoot;
    private readonly IGraphicsDevice _device;
    private readonly Dictionary<Guid, TextureHandle> _textures = [];
    private readonly Dictionary<(IAudioDevice, Guid), SoundHandle> _sounds = [];

    /// <summary>Creates a library over a cache folder, bound to the device textures upload to.</summary>
    public AssetLibrary(string libraryRoot, IGraphicsDevice device)
    {
        ArgumentException.ThrowIfNullOrEmpty(libraryRoot);
        ArgumentNullException.ThrowIfNull(device);
        _libraryRoot = libraryRoot;
        _device = device;
        Directory.CreateDirectory(libraryRoot);
    }

    /// <summary>Imports every database entry whose importer is registered; returns the pass counts.</summary>
    public ImportReport ImportAll(AssetDatabase database, IReadOnlyDictionary<string, IAssetImporter> importers)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(importers);

        var imported = 0;
        var cacheHits = 0;
        foreach (var entry in database.Entries)
        {
            if (!importers.TryGetValue(ImporterOf(entry, database), out var importer))
            {
                continue;
            }

            var artifact = ArtifactPath(entry);
            if (File.Exists(artifact))
            {
                cacheHits++;
                continue;
            }

            var sourcePath = Path.Combine(database.Root, entry.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(artifact)!);
            using var output = File.Create(artifact);
            importer.Import(sourcePath, output);
            imported++;
        }

        return new ImportReport(imported, cacheHits);
    }

    /// <summary>
    /// Loads the texture for an asset from its fresh artifact, caching the handle by asset id.
    /// Replaces a cached handle when a re-import produced a new hash.
    /// </summary>
    public TextureHandle LoadTexture(AssetDatabase database, Guid id)
    {
        ArgumentNullException.ThrowIfNull(database);
        var entry = database.Find(id) ?? throw new ArgumentException($"Asset {id} is not in the database.", nameof(id));
        if (_textures.TryGetValue(id, out var cached))
        {
            return cached;
        }

        var artifact = ArtifactPath(entry);
        if (!File.Exists(artifact))
        {
            throw new FileNotFoundException($"Asset '{entry.Path}' has no imported artifact; run ImportAll first.", artifact);
        }

        var (width, height, pixels) = ReadTextureArtifact(artifact);
        var handle = _device.CreateTexture(width, height, pixels);
        _textures[id] = handle;
        return handle;
    }

    /// <summary>Loads the sound for an asset into the device, caching the handle per device and asset id.</summary>
    public SoundHandle LoadSound(IAudioDevice device, AssetDatabase database, Guid id)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(database);
        var entry = database.Find(id) ?? throw new ArgumentException($"Asset {id} is not in the database.", nameof(id));
        if (_sounds.TryGetValue((device, id), out var cached))
        {
            return cached;
        }

        var artifact = ArtifactPath(entry);
        if (!File.Exists(artifact))
        {
            throw new FileNotFoundException($"Asset '{entry.Path}' has no imported artifact; run ImportAll first.", artifact);
        }

        var (channels, sampleRate, samples) = ReadSoundArtifact(artifact);
        var handle = device.CreateSound(samples, channels, sampleRate);
        _sounds[(device, id)] = handle;
        return handle;
    }

    /// <summary>Decodes a texture artifact file: magic, version, width, height, RGBA bytes.</summary>
    public static (int Width, int Height, byte[] Pixels) ReadTextureArtifact(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 16
            || !bytes.AsSpan(0, 4).SequenceEqual(TextureMagicBytes)
            || BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4)) != ArtifactVersion)
        {
            throw new InvalidDataException($"Artifact '{path}' has an unknown format.");
        }

        var width = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8));
        var height = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12));
        if (width <= 0 || height <= 0 || bytes.Length < 16 + (width * height * 4))
        {
            throw new InvalidDataException($"Artifact '{path}' is truncated.");
        }

        return (width, height, bytes.AsSpan(16, width * height * 4).ToArray());
    }

    /// <summary>Decodes a sound artifact file: magic, version, channels, sample rate, interleaved float PCM.</summary>
    public static (int Channels, int SampleRate, float[] Samples) ReadSoundArtifact(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 20
            || !bytes.AsSpan(0, 4).SequenceEqual(SoundMagicBytes)
            || BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4)) != ArtifactVersion)
        {
            throw new InvalidDataException($"Artifact '{path}' has an unknown format.");
        }

        var channels = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8));
        var sampleRate = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12));
        var count = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(16));
        if (channels is not (1 or 2) || sampleRate <= 0 || count < 0 || bytes.Length < 20 + (count * 4))
        {
            throw new InvalidDataException($"Artifact '{path}' is truncated or invalid.");
        }

        var samples = new float[count];
        for (var i = 0; i < count; i++)
        {
            samples[i] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(20 + (i * 4)));
        }

        return (channels, sampleRate, samples);
    }

    private string ArtifactPath(AssetEntry entry) =>
        Path.Combine(_libraryRoot, "imports", entry.Id.ToString("D"), $"{entry.SourceHash:x16}{entry.MetaHash:x16}.bin");

    private static string ImporterOf(AssetEntry entry, AssetDatabase database)
    {
        var metaPath = Path.Combine(database.Root, entry.Path) + ".meta";
        return AssetMeta.ReadFile(metaPath).Importer;
    }
}
