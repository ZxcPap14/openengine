using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Graphics;
using OpenEngine.UI;
using Xunit;

namespace OpenEngine.Graphics.D3D11.Tests;

/// <summary>
/// Renders a fixed UI scene with the WARP rasterizer and compares it with a committed baseline.
/// Set <c>OE_UPDATE_GOLDEN=1</c> to regenerate the baseline.
/// </summary>
public sealed class UiGoldenTests
{
    private const int Size = 128;
    private const int Tolerance = 3;

    [Fact]
    public void Ui_scene_matches_the_golden_image()
    {
        var pixels = RenderUi();

        var baselinePath = GoldenPaths.Baseline("ui_scene.bmp");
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

    private static byte[] RenderUi()
    {
        using var device = new D3D11GraphicsDevice(0, Size, Size, forceSoftware: true);
        var ui = new UiContext(device.WhiteTexture);
        var sprites = new SpriteInstance[16];

        ui.Begin(new OpenEngine.Contracts.Input.MouseState(Vector2.Zero, Vector2.Zero, 0f, 0, 0, 0), Size, Size);
        ui.Rect(UiRect.Anchor(UiAnchor.TopLeft, Size, Size, 108, 108, 10), new Vector4(0.15f, 0.17f, 0.25f, 1f));
        ui.Button("play", new UiRect(18, 18, 92, 24), new Vector4(0.9f, 0.55f, 0.2f, 1f));
        ui.ProgressBar(new UiRect(18, 52, 92, 12), 0.65f, new Vector4(0.3f, 0.75f, 0.35f, 1f));
        var written = ui.End(sprites);

        // Screen space: an ortho over (0,0)-(w,h), which is the world camera centered on the screen.
        var camera = new Camera2D { Position = new Vector2(Size / 2f, Size / 2f), Zoom = 1f, PixelSnap = false };

        device.BeginFrame(new Vector4(0.1f, 0.2f, 0.3f, 1f));
        device.DrawSprites(sprites.AsSpan(0, written), camera.CreateViewProjection(Size, Size));
        device.EndFrame();

        var pixels = new byte[Size * Size * 4];
        device.ReadPixels(pixels);
        return pixels;
    }
}
