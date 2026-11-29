namespace OpenEngine.Core.Assets;

using System.Numerics;
using OpenEngine.Contracts.Graphics;

/// <summary>What one content build did.</summary>
/// <param name="Imported">Assets imported this run.</param>
/// <param name="CacheHits">Assets skipped because the hashed artifact already existed.</param>
/// <param name="ContentFiles">Files laid out in <c>Content/</c>.</param>
public readonly record struct GameBuildReport(int Imported, int CacheHits, int ContentFiles);

/// <summary>
/// Prepares a game's content folder: validates <c>game.json</c>, imports every asset into the
/// library cache and lays the artifacts out in <c>Content/</c> under stable names. Incremental
/// by the same rule as the pipeline — a rebuild is decided by hashes, never by file times.
/// </summary>
/// <remarks>
/// The build stops at content; publishing the executable is the tool's job (tools/GameBuilder),
/// so this class stays free of process spawning and unit-testable.
/// </remarks>
public static class GameContentBuilder
{
    /// <summary>Validates the manifest, imports assets and fills <c>Content/</c>; returns the pass counts.</summary>
    public static GameBuildReport Build(string gameDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(gameDirectory);
        if (!Directory.Exists(gameDirectory))
        {
            throw new DirectoryNotFoundException($"Game directory '{gameDirectory}' does not exist.");
        }

        // Validation first: a game whose manifest cannot be read must not get half a content folder.
        GameManifestFile.ReadFile(Path.Combine(gameDirectory, "game.json"));

        var assets = Path.Combine(gameDirectory, "Assets");
        if (!Directory.Exists(assets))
        {
            throw new DirectoryNotFoundException($"Game directory '{gameDirectory}' has no 'Assets' folder.");
        }

        var database = new AssetDatabase(assets);
        database.Scan();

        // The cache import needs no device — only loading textures does, and the builder never loads.
        var library = new AssetLibrary(Path.Combine(gameDirectory, "Library"), new NullTextureDevice());
        var importReport = library.ImportAll(database, GameContent.StandardImporters());

        var content = Path.Combine(gameDirectory, "Content");
        Directory.CreateDirectory(content);
        var files = 0;
        foreach (var entry in database.Entries)
        {
            var artifact = LibraryArtifactPath(gameDirectory, entry);
            if (!File.Exists(artifact))
            {
                // Entries whose importer nobody registered ("raw" stays only if unregistered) are
                // not part of the content; with the standard importer set this cannot happen.
                continue;
            }

            var target = Path.Combine(content, GameContent.ContentFileName(entry.Path));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(artifact, target, overwrite: true);
            files++;
        }

        return new GameBuildReport(importReport.Imported, importReport.CacheHits, files);
    }

    private static string LibraryArtifactPath(string gameDirectory, AssetEntry entry) =>
        Path.Combine(gameDirectory, "Library", "imports", entry.Id.ToString("D"), $"{entry.SourceHash:x16}{entry.MetaHash:x16}.bin");

    /// <summary>A device that never uploads anything: the builder only imports, never loads.</summary>
    private sealed class NullTextureDevice : IGraphicsDevice
    {
        public int Width => 0;
        public int Height => 0;
        public void Resize(int width, int height) { }
        public void BeginFrame(Vector4 clearColor) { }
        public TextureHandle CreateTexture(int width, int height, ReadOnlySpan<byte> rgbaPixels) => default;
        public TextureHandle CreateRenderTarget(int width, int height) => default;
        public void SetRenderTarget(TextureHandle? target) { }
        public void SetSampler(TextureFilter filter) { }
        public void DrawSprites(ReadOnlySpan<SpriteInstance> sprites, Matrix4x4 viewProjection, SpriteDrawMode mode = SpriteDrawMode.Textured) { }
        public void EndFrame() { }
        public void Dispose() { }
    }
}
