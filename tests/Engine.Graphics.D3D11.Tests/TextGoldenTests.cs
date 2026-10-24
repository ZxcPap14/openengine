using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Graphics;
using OpenEngine.Graphics.Text;
using Xunit;

namespace OpenEngine.Graphics.D3D11.Tests;

/// <summary>
/// Renders Cyrillic text through the SDF sampling shader with the WARP rasterizer and
/// compares it with a committed baseline: one line at the reference size, one scaled up,
/// where the distance field's anti-aliasing is visible. Set <c>OE_UPDATE_GOLDEN=1</c> to
/// regenerate the baseline.
/// </summary>
public sealed class TextGoldenTests
{
    private const int Size = 128;
    private const int Tolerance = 3;

    [Fact]
    public void Text_scene_matches_the_golden_image()
    {
        var pixels = RenderText();

        var baselinePath = GoldenPaths.Baseline("text_scene.bmp");
        if (Environment.GetEnvironmentVariable("OE_UPDATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(baselinePath)!);
            File.WriteAllBytes(baselinePath, Bmp.Write(pixels, Size, Size));
            return;
        }

        Assert.True(File.Exists(baselinePath), $"Golden baseline missing: {baselinePath}");
        var expected = Bmp.Read(File.ReadAllBytes(baselinePath), out var width, out var height);
        Assert.Equal(Size, width);
        Assert.Equal(Size, height);

        var mismatches = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            if (System.Math.Abs(pixels[i] - expected[i]) > Tolerance)
            {
                mismatches++;
            }
        }

        Assert.True(mismatches == 0, $"{mismatches} channel values differ from the golden image.");
    }

    [Fact]
    public void Rendering_the_same_text_twice_is_deterministic()
    {
        Assert.Equal(RenderText(), RenderText());
    }

    private static byte[] RenderText()
    {
        using var device = new D3D11GraphicsDevice(0, Size, Size, forceSoftware: true);
        using var stream = File.OpenRead(FindFont());
        var atlas = FontAtlas.Bake(device, stream, 16);
        Assert.True(atlas.Texture.IsValid);

        var sprites = new SpriteInstance[64];
        // Small line at the reference size, then the same text at 3x: if the shader sampled
        // plain coverage instead of the distance field, the scaled line would show hard stairs.
        var written = atlas.Write("Привет, Ёё 123", new Vector2(4, 24), 1f, new Vector4(0.9f, 0.95f, 1f, 1f), 0.1f, sprites.AsSpan());
        written += atlas.Write("Привет, Ёё 123", new Vector2(4, 60), 3f, new Vector4(1f, 0.75f, 0.25f, 1f), 0.2f, sprites.AsSpan(written));
        Assert.True(written > 20);

        var camera = new Camera2D { Position = new Vector2(Size / 2f, Size / 2f), Zoom = 1f, PixelSnap = false };

        device.BeginFrame(new Vector4(0.1f, 0.2f, 0.3f, 1f));
        device.DrawSprites(sprites.AsSpan(0, written), camera.CreateViewProjection(Size, Size), SpriteDrawMode.SignedDistanceField);
        device.EndFrame();

        var pixels = new byte[Size * Size * 4];
        device.ReadPixels(pixels);
        return pixels;
    }

    private static string FindFont()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "DejaVuSans.ttf");
        Assert.True(File.Exists(path), $"DejaVuSans.ttf was not copied to the test output: {path}");
        return path;
    }
}
