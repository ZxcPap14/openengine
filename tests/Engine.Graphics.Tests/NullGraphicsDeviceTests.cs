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
    public void Render_targets_are_created_and_tracked()
    {
        using var device = new NullGraphicsDevice(320, 240);
        var target = device.CreateRenderTarget(160, 120);

        Assert.Equal(1, device.RenderTargetsCreated);

        device.SetRenderTarget(target);
        device.BeginFrame(new Vector4(0f, 0f, 0f, 1f));
        Assert.Equal(target, device.LastRenderTarget);

        device.SetRenderTarget(null);
        device.BeginFrame(new Vector4(0f, 0f, 0f, 1f));
        Assert.Null(device.LastRenderTarget);
    }

    [Fact]
    public void Render_target_rejects_bad_sizes()
    {
        using var device = new NullGraphicsDevice();

        Assert.Throws<ArgumentOutOfRangeException>(() => device.CreateRenderTarget(0, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => device.CreateRenderTarget(10, -1));
    }

    [Fact]
    public void Sampler_starts_linear_and_keeps_the_last_choice()
    {
        using var device = new NullGraphicsDevice();
        Assert.Equal(TextureFilter.Linear, device.Sampler);

        device.SetSampler(TextureFilter.Point);
        device.BeginFrame(new Vector4(0f, 0f, 0f, 1f));

        Assert.Equal(TextureFilter.Point, device.Sampler);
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
