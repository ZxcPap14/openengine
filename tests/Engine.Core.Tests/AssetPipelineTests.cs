using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Core.Assets;
using OpenEngine.Core.Localization;
using Xunit;

namespace OpenEngine.Core.Tests;

/// <summary>Counts texture uploads; the library only needs creation to succeed.</summary>
internal sealed class FakeTextureDevice : IGraphicsDevice
{
    public int Created { get; private set; }

    public int Width => 1;

    public int Height => 1;

    public void Resize(int width, int height) { }

    public void BeginFrame(Vector4 clearColor) { }

    public TextureHandle CreateTexture(int width, int height, ReadOnlySpan<byte> rgbaPixels)
    {
        Created++;
        return new TextureHandle(Created);
    }

    public TextureHandle CreateRenderTarget(int width, int height)
    {
        Created++;
        return new TextureHandle(Created);
    }

    public void SetRenderTarget(TextureHandle? target) { }

    public void SetSampler(TextureFilter filter) { }

    public void DrawSprites(ReadOnlySpan<SpriteInstance> sprites, Matrix4x4 viewProjection, SpriteDrawMode mode = SpriteDrawMode.Textured) { }

    public void EndFrame() { }

    public void Dispose() { }
}

public sealed class AssetDatabaseTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "oe-assets-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Scan_creates_meta_with_stable_guid()
    {
        WriteAsset("a.bmp", BmpImage.Encode([1, 2, 3, 4], 1, 1));
        var database = new AssetDatabase(_root);

        var first = database.Scan();
        var second = database.Scan();

        Assert.Single(first);
        Assert.Equal(first[0].Id, second[0].Id);
        Assert.Equal("a.bmp", first[0].Path);
        Assert.True(File.Exists(Combine(_root, "a.bmp.meta")));
    }

    [Fact]
    public void Editing_the_source_changes_the_hash()
    {
        WriteAsset("a.bmp", BmpImage.Encode([1, 2, 3, 4], 1, 1));
        var database = new AssetDatabase(_root);
        var before = database.Scan()[0];

        WriteAsset("a.bmp", BmpImage.Encode([9, 9, 9, 9], 1, 1));
        var after = database.Scan()[0];

        Assert.Equal(before.Id, after.Id);
        Assert.NotEqual(before.SourceHash, after.SourceHash);
    }

    [Fact]
    public void Deleted_source_leaves_the_scan()
    {
        WriteAsset("a.bmp", BmpImage.Encode([1, 2, 3, 4], 1, 1));
        var database = new AssetDatabase(_root);
        Assert.Single(database.Scan());

        File.Delete(Combine(_root, "a.bmp"));
        Assert.Empty(database.Scan());
        // The .meta stays so an undo can restore the asset with the same identity.
        Assert.True(File.Exists(Combine(_root, "a.bmp.meta")));
    }

    [Fact]
    public void Meta_reader_rejects_identity_less_files()
    {
        WriteAsset("a.bmp", BmpImage.Encode([1, 2, 3, 4], 1, 1));
        File.WriteAllText(Combine(_root, "a.bmp.meta"), "{ \"importer\": \"texture\" }");
        var database = new AssetDatabase(_root);

        Assert.Throws<InvalidDataException>(() => database.Scan());
    }

    [Fact]
    public void Import_uses_the_cache_and_reimports_on_change()
    {
        WriteAsset("a.bmp", BmpImage.Encode([1, 2, 3, 4], 1, 1));
        var database = new AssetDatabase(_root);
        database.Scan();
        var libraryRoot = Combine(_root, "Library");
        using var device = new FakeTextureDevice();
        var library = new AssetLibrary(libraryRoot, device);
        var importers = new Dictionary<string, IAssetImporter> { ["texture"] = new TextureBmpImporter() };

        var first = library.ImportAll(database, importers);
        Assert.Equal(1, first.Imported);
        Assert.Equal(0, first.CacheHits);

        var second = library.ImportAll(database, importers);
        Assert.Equal(0, second.Imported);
        Assert.Equal(1, second.CacheHits);

        var handle = library.LoadTexture(database, database.Entries[0].Id);
        Assert.Equal(handle, library.LoadTexture(database, database.Entries[0].Id));

        // A source edit produces a new hash: the old artifact no longer satisfies the entry.
        WriteAsset("a.bmp", BmpImage.Encode([8, 8, 8, 8], 1, 1));
        database.Scan();
        var third = library.ImportAll(database, importers);
        Assert.Equal(1, third.Imported);
    }

    [Fact]
    public void LoadTexture_rejects_unknown_ids_and_missing_artifacts()
    {
        WriteAsset("a.bmp", BmpImage.Encode([1, 2, 3, 4], 1, 1));
        var database = new AssetDatabase(_root);
        database.Scan();
        using var device = new FakeTextureDevice();
        var library = new AssetLibrary(Combine(_root, "Library"), device);

        Assert.Throws<ArgumentException>(() => library.LoadTexture(database, Guid.NewGuid()));
        Assert.Throws<FileNotFoundException>(() => library.LoadTexture(database, database.Entries[0].Id));
    }

    [Fact]
    public void Meta_files_are_skipped_as_sources()
    {
        WriteAsset("a.bmp", BmpImage.Encode([1, 2, 3, 4], 1, 1));
        var database = new AssetDatabase(_root);
        database.Scan();

        Assert.Single(database.Scan());
    }

    private void WriteAsset(string name, byte[] bytes)
    {
        Directory.CreateDirectory(_root);
        File.WriteAllBytes(Combine(_root, name), bytes);
    }

    private static string Combine(string root, string name) => System.IO.Path.Combine(root, name);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}

public sealed class BmpImageTests
{
    [Fact]
    public void Round_trips_32_bit_pixels()
    {
        var pixels = new byte[16];
        pixels[0] = 10;
        pixels[1] = 20;
        pixels[2] = 30;
        pixels[3] = 40;
        var bmp = BmpImage.Encode(pixels, 2, 2);

        var decoded = BmpImage.Decode(bmp, out var width, out var height);

        Assert.Equal(2, width);
        Assert.Equal(2, height);
        Assert.Equal(pixels, decoded);
    }

    [Fact]
    public void Decodes_24_bit_with_opaque_alpha_and_row_padding()
    {
        // 2x1 image, 3 bytes per pixel, stride padded to 4.
        var bytes = new byte[14 + 40 + 8];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(10), 14 + 40);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(14), 40);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), 2);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(26), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(28), 24);
        bytes[54] = 1; // blue
        bytes[55] = 2; // green
        bytes[56] = 3; // red
        bytes[57] = 5; // second pixel: blue
        bytes[58] = 6; // green
        bytes[59] = 7; // red
        bytes[60] = 0; // row padding
        bytes[61] = 0;

        var decoded = BmpImage.Decode(bytes, out var width, out var height);

        Assert.Equal(2, width);
        Assert.Equal(1, height);
        Assert.Equal(3, decoded[0]);
        Assert.Equal(2, decoded[1]);
        Assert.Equal(1, decoded[2]);
        Assert.Equal(255, decoded[3]);
        Assert.Equal(7, decoded[4]);
        Assert.Equal(6, decoded[5]);
        Assert.Equal(5, decoded[6]);
    }

    [Fact]
    public void Rejects_compressed_truncated_and_foreign_files()
    {
        var compressed = BmpImage.Encode([1, 2, 3, 4], 1, 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(compressed.AsSpan(30), 1);
        Assert.Throws<InvalidDataException>(() => BmpImage.Decode(compressed, out _, out _));

        Assert.Throws<InvalidDataException>(() => BmpImage.Decode([1, 2, 3], out _, out _));

        var wrongDepth = BmpImage.Encode([1, 2, 3, 4], 1, 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(wrongDepth.AsSpan(28), 16);
        Assert.Throws<InvalidDataException>(() => BmpImage.Decode(wrongDepth, out _, out _));
    }
}

public sealed class StringTableFileTests
{
    [Fact]
    public void Loads_locales_keys_and_comments()
    {
        var text = """
            # a comment

            [locale 0]
            1=Привет
            2=Мир
            3=Только в дефолте

            [locale 1]
            1=Hello
            2=World
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text));
        var table = new StringTable(0);
        StringTableFile.Load(stream, table);

        table.Locale = 0;
        Assert.Equal("Привет", table.Get(1));
        table.Locale = 1;
        Assert.Equal("Hello", table.Get(1));
        Assert.Equal("World", table.Get(2));
        // A key missing from the active locale falls back to the default one.
        Assert.Equal("Только в дефолте", table.Get(3));
    }

    [Fact]
    public void Empty_stream_leaves_the_table_empty()
    {
        using var stream = new MemoryStream();
        var table = new StringTable(0);
        StringTableFile.Load(stream, table);

        Assert.Equal("7", table.Get(7));
    }

    [Fact]
    public void Malformed_lines_throw()
    {
        Assert.Throws<InvalidDataException>(() => Load("no-header=1"));
        Assert.Throws<InvalidDataException>(() => Load("[locale x]\n1=a"));
        Assert.Throws<InvalidDataException>(() => Load("[locale 0]\nnot-a-pair"));
    }

    private static void Load(string text)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text));
        StringTableFile.Load(stream, new StringTable(0));
    }
}
