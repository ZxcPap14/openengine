using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Graphics;
using Xunit;

namespace OpenEngine.Graphics.D3D11.Tests;

/// <summary>
/// Renders a fixed scene with the WARP rasterizer and compares it with a committed baseline.
/// Set <c>OE_UPDATE_GOLDEN=1</c> to regenerate the baseline.
/// </summary>
public sealed class GoldenImageTests
{
    private const int Size = 128;
    private const int Tolerance = 3;

    [Fact]
    public void Sprite_scene_matches_the_golden_image()
    {
        var pixels = RenderScene();

        var baselinePath = GoldenPaths.Baseline("sprite_scene.bmp");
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
    public void Known_points_have_the_expected_colors()
    {
        var pixels = RenderScene();

        // Clear color: 0.1, 0.2, 0.3 -> 26, 51, 77.
        AssertClose(pixels, 0, 0, 26, 51, 77);

        // Red quad covers 24..64 on both axes.
        AssertClose(pixels, 44, 44, 255, 0, 0);

        // Green quad starts at 88.
        AssertClose(pixels, 100, 36, 0, 255, 0);

        // Checkerboard has light and dark cells; the two points must differ.
        var first = PixelAt(pixels, 70, 100);
        var second = PixelAt(pixels, 95, 100);
        Assert.NotEqual(first, second);
    }

    private static (byte R, byte G, byte B, byte A) PixelAt(byte[] pixels, int x, int y)
    {
        var index = ((y * Size) + x) * 4;
        return (pixels[index], pixels[index + 1], pixels[index + 2], pixels[index + 3]);
    }

    private static void AssertClose(byte[] pixels, int x, int y, byte r, byte g, byte b)
    {
        var pixel = PixelAt(pixels, x, y);
        Assert.InRange(pixel.R, r - 4, r + 4);
        Assert.InRange(pixel.G, g - 4, g + 4);
        Assert.InRange(pixel.B, b - 4, b + 4);
        Assert.Equal(255, pixel.A);
    }

    [Fact]
    public void Rendering_the_same_scene_twice_is_deterministic()
    {
        Assert.Equal(RenderScene(), RenderScene());
    }

    [Fact]
    public void Headless_device_uses_the_software_rasterizer()
    {
        using var device = new D3D11GraphicsDevice(0, Size, Size, forceSoftware: true);

        Assert.True(device.IsSoftware);
        Assert.Equal(Size, device.Width);
    }

    [Fact]
    public void Read_pixels_rejects_a_small_buffer()
    {
        using var device = new D3D11GraphicsDevice(0, Size, Size, forceSoftware: true);

        Assert.Throws<ArgumentException>(() => device.ReadPixels(new byte[16]));
    }

    private static byte[] RenderScene()
    {
        using var device = new D3D11GraphicsDevice(0, Size, Size, forceSoftware: true);

        var white = device.WhiteTexture;
        var checker = CreateCheckerboard(device, 8);
        var sprites = new[]
        {
            new SpriteInstance(new Vector2(24, 24), new Vector2(40, 40), new Vector4(0, 0, 1, 1), white, color: new Vector4(1f, 0f, 0f, 1f)),
            new SpriteInstance(new Vector2(88, 24), new Vector2(24, 24), new Vector4(0, 0, 1, 1), white, color: new Vector4(0f, 1f, 0f, 1f)),
            new SpriteInstance(new Vector2(64, 96), new Vector2(48, 48), new Vector4(0, 0, 1, 1), checker),
            new SpriteInstance(
                new Vector2(24, 96),
                new Vector2(24, 24),
                new Vector4(0, 0, 1, 1),
                white,
                rotation: 0f,
                color: new Vector4(0f, 0.5f, 1f, 1f)),
        };

        var camera = new Camera2D { Position = new Vector2(Size / 2f, Size / 2f), Zoom = 1f, PixelSnap = false };

        device.BeginFrame(new Vector4(0.1f, 0.2f, 0.3f, 1f));
        device.DrawSprites(sprites, camera.CreateViewProjection(Size, Size));
        device.EndFrame();

        var pixels = new byte[Size * Size * 4];
        device.ReadPixels(pixels);
        return pixels;
    }

    private static TextureHandle CreateCheckerboard(D3D11GraphicsDevice device, int cell)
    {
        const int width = 16;
        const int height = 16;
        var pixels = new byte[width * height * 4];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var index = ((y * width) + x) * 4;
                var light = ((x / cell) + (y / cell)) % 2 == 0;

                pixels[index] = (byte)(light ? 230 : 30);
                pixels[index + 1] = (byte)(light ? 200 : 60);
                pixels[index + 2] = (byte)(light ? 90 : 140);
                pixels[index + 3] = 255;
            }
        }

        return device.CreateTexture(width, height, pixels);
    }
}

/// <summary>Resolves the repository root from the test output folder.</summary>
internal static class GoldenPaths
{
    public static string RepoRoot { get; } = FindRoot();

    public static string Baseline(string name) => Path.Combine(RepoRoot, "tests", "GoldenImages", name);

    private static string FindRoot()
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
