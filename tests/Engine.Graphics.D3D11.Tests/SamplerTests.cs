using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Graphics;
using Xunit;

namespace OpenEngine.Graphics.D3D11.Tests;

/// <summary>
/// A two-texel texture of pure red and pure green, magnified sixteen times: point sampling keeps
/// every pixel one of the two colours, linear sampling blends them across the seam.
/// </summary>
public sealed class SamplerTests
{
    private const int Width = 32;
    private const int Height = 8;

    [Fact]
    public void Point_sampling_keeps_magnified_texels_flat()
    {
        var linear = Render(TextureFilter.Linear, SpriteDrawMode.Textured);
        var point = Render(TextureFilter.Point, SpriteDrawMode.Textured);

        Assert.True(HasBlend(linear), "linear sampling must blend across the texel seam");
        Assert.False(HasBlend(point), "point sampling must not blend");
    }

    [Fact]
    public void Signed_distance_field_mode_samples_linear_despite_the_point_filter()
    {
        var textured = Render(TextureFilter.Point, SpriteDrawMode.Textured);
        var distanceField = Render(TextureFilter.Point, SpriteDrawMode.SignedDistanceField);

        Assert.False(HasBlend(textured));
        Assert.NotEqual(textured, distanceField);
    }

    private static bool HasBlend(byte[] pixels)
    {
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] > 20 && pixels[i + 1] > 20)
            {
                return true;
            }
        }

        return false;
    }

    private static byte[] Render(TextureFilter filter, SpriteDrawMode mode)
    {
        using var device = new D3D11GraphicsDevice(0, Width, Height, forceSoftware: true);
        var texture = device.CreateTexture(2, 1, [255, 0, 0, 255, 0, 255, 0, 255]);
        var sprites = new[]
        {
            new SpriteInstance(Vector2.Zero, new Vector2(Width, Height), new Vector4(0, 0, 1, 1), texture),
        };

        var camera = new Camera2D { Position = new Vector2(Width / 2f, Height / 2f), Zoom = 1f, PixelSnap = false };

        device.BeginFrame(new Vector4(0f, 0f, 0f, 1f));
        device.SetSampler(filter);
        device.DrawSprites(sprites, camera.CreateViewProjection(Width, Height), mode);
        device.EndFrame();

        var pixels = new byte[Width * Height * 4];
        device.ReadPixels(pixels);
        return pixels;
    }
}
