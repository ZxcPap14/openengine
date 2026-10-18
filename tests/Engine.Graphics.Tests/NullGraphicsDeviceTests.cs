using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Graphics.Null;
using Xunit;

namespace OpenEngine.Graphics.Tests;

public sealed class NullGraphicsDeviceTests
{
    [Fact]
    public void Records_frames_and_sprites()
    {
        using var device = new NullGraphicsDevice(640, 480);
        var sprites = new[]
        {
            new SpriteInstance(Vector2.Zero, Vector2.One, new Vector4(0, 0, 1, 1), new TextureHandle(0)),
            new SpriteInstance(Vector2.One, Vector2.One, new Vector4(0, 0, 1, 1), new TextureHandle(0)),
        };
        var viewProjection = Matrix4x4.Identity;

        device.BeginFrame(new Vector4(0.1f, 0.2f, 0.3f, 1f));
        device.DrawSprites(sprites, viewProjection);
        device.EndFrame();

        Assert.Equal(1, device.Frames);
        Assert.Equal(1, device.DrawCalls);
        Assert.Equal(2, device.SpritesSubmitted);
        Assert.Equal(new Vector4(0.1f, 0.2f, 0.3f, 1f), device.LastClearColor);
        Assert.Equal(viewProjection, device.LastViewProjection);
    }

    [Fact]
    public void Resize_updates_back_buffer()
    {
        using var device = new NullGraphicsDevice();
        device.Resize(1920, 1080);

        Assert.Equal(1920, device.Width);
        Assert.Equal(1080, device.Height);
    }
}
