using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Graphics;
using OpenEngine.Graphics.Null;
using OpenEngine.Graphics.Text;
using Xunit;

namespace OpenEngine.Graphics.Tests;

/// <summary>
/// Bakes the committed DejaVu Sans into an atlas on the null device and checks the metrics,
/// shaping and buffer discipline of the result.
/// </summary>
public sealed class FontAtlasTests
{
    private static FontAtlas Bake(NullGraphicsDevice? device = null, int pixelHeight = 32, FontAtlasOptions? options = null)
    {
        device ??= new NullGraphicsDevice();
        return FontAtlas.Bake(device, File.OpenRead(FindFont()), pixelHeight, options);
    }

    private static string FindFont()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "DejaVuSans.ttf");
        Assert.True(File.Exists(path), $"DejaVuSans.ttf was not copied to the test output: {path}");
        return path;
    }

    [Fact]
    public void Baking_uploads_one_texture_and_reports_the_font_metrics()
    {
        var device = new NullGraphicsDevice();
        var atlas = Bake(device);

        Assert.Equal(1, device.TexturesCreated);
        Assert.True(atlas.Texture.IsValid);
        Assert.True(atlas.Ascent > 0f);
        Assert.True(atlas.Descent < 0f);
        // ScaleForPixelHeight makes ascent+|descent| equal the requested pixel height.
        Assert.Equal(32f, atlas.Ascent - atlas.Descent, 1f);
        Assert.Equal(32f, atlas.LineHeight, 1f);
        Assert.Equal(1024, atlas.AtlasWidth);
        Assert.Equal(1024, atlas.AtlasHeight);
    }

    [Fact]
    public void Baking_rejects_invalid_input()
    {
        Assert.Throws<ArgumentNullException>(() => FontAtlas.Bake(null!, Stream.Null, 32));
        Assert.Throws<ArgumentNullException>(() => FontAtlas.Bake(new NullGraphicsDevice(), (Stream)null!, 32));
        Assert.Throws<ArgumentOutOfRangeException>(() => Bake(pixelHeight: 0));
        Assert.Throws<ArgumentException>(() => FontAtlas.Bake(new NullGraphicsDevice(), new MemoryStream([1, 2, 3]), 32));
    }

    [Fact]
    public void Measure_sums_advances_and_the_kerning_table_is_live()
    {
        var atlas = Bake();
        var single = atlas.Measure("A", 1f);

        // DejaVu advances are unchanged by a neighbouring A.
        Assert.Equal(2f * single.X, atlas.Measure("AA", 1f).X, 2f);

        // DejaVu kerns A/V tighter and A/W looser than two plain As.
        Assert.True(atlas.Measure("AV", 1f).X < atlas.Measure("AA", 1f).X);
        Assert.True(atlas.Measure("AW", 1f).X > atlas.Measure("AA", 1f).X);
    }

    [Fact]
    public void Measure_scales_linearly()
    {
        var atlas = Bake();
        Assert.Equal(4f * atlas.Measure("Привет", 1f).X, atlas.Measure("Привет", 4f).X, 2f);
    }

    [Fact]
    public void Newline_starts_a_line_at_the_same_x()
    {
        var atlas = Bake();
        var size = atlas.Measure("Один\nДва", 1f);
        Assert.Equal(2f * atlas.LineHeight, size.Y, 2f);

        var sprites = new SpriteInstance[16];
        var first = atlas.Write("Один", Vector2.Zero, 1f, Vector4.One, 0f, sprites.AsSpan(0, 8));
        var second = atlas.Write("Два", Vector2.Zero, 1f, Vector4.One, 0f, sprites.AsSpan(8, 8));
        var both = atlas.Write("Один\nДва", Vector2.Zero, 1f, Vector4.One, 0f, sprites);

        Assert.True(first > 0);
        Assert.True(second > 0);
        Assert.Equal(first + second, both);

        // The same glyph on both lines sits exactly one line height apart.
        var pair = atlas.Write("О\nО", Vector2.Zero, 1f, Vector4.One, 0f, sprites);
        Assert.Equal(2, pair);
        Assert.Equal(sprites[0].Position.Y + atlas.LineHeight, sprites[1].Position.Y, 2f);
        Assert.Equal(sprites[0].Position.X, sprites[1].Position.X, 2f);
    }

    [Fact]
    public void Uncovered_codepoints_render_the_same_tofu_box()
    {
        var atlas = Bake();
        // Tofu advance is 0.7 of the pixel height.
        Assert.Equal(0.7f * atlas.PixelHeight, atlas.Measure("漢", 1f).X, 2f);

        var sprites = new SpriteInstance[4];
        atlas.Write("漢字", Vector2.Zero, 1f, Vector4.One, 0f, sprites.AsSpan());
        Assert.Equal(sprites[0].Uv, sprites[1].Uv);
        Assert.Equal(sprites[0].Size, sprites[1].Size);
    }

    [Fact]
    public void Spaces_advance_but_draw_nothing()
    {
        var atlas = Bake();
        var width = atlas.Measure("a a", 1f).X;
        Assert.True(width > atlas.Measure("aa", 1f).X);

        var sprites = new SpriteInstance[4];
        Assert.Equal(2, atlas.Write("a a", Vector2.Zero, 1f, Vector4.One, 0f, sprites.AsSpan()));
    }

    [Fact]
    public void Write_throws_when_the_destination_is_too_small()
    {
        var atlas = Bake();
        var sprites = new SpriteInstance[1];
        Assert.Throws<InvalidOperationException>(
            () => atlas.Write("aaaa", Vector2.Zero, 1f, Vector4.One, 0f, sprites.AsSpan()));
    }

    [Fact]
    public void Measure_and_write_allocate_nothing_in_steady_state()
    {
        var atlas = Bake();
        var text = "Привет, мир! Жёсткий Ёё «SDF» — 123";
        var sprites = new SpriteInstance[64];
        _ = atlas.Measure(text, 1f);
        _ = atlas.Write(text, Vector2.Zero, 1f, Vector4.One, 0f, sprites.AsSpan());

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var before = GC.GetAllocatedBytesForCurrentThread();
        _ = atlas.Measure(text, 1f);
        _ = atlas.Write(text, Vector2.Zero, 1f, Vector4.One, 0f, sprites.AsSpan());
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
