using System.Numerics;
using OpenEngine.Contracts.Graphics;

namespace OpenEngine.Graphics.Null;

/// <summary>
/// Device that draws nothing and records what it was asked to draw. Used by tests and by
/// headless runs, and it is the proof that the renderer really is replaceable.
/// </summary>
public sealed class NullGraphicsDevice : IGraphicsDevice
{
    /// <summary>Creates a device with an initial back-buffer size.</summary>
    public NullGraphicsDevice(int width = 1280, int height = 720)
    {
        Width = width;
        Height = height;
    }

    /// <inheritdoc />
    public int Width { get; private set; }

    /// <inheritdoc />
    public int Height { get; private set; }

    /// <summary>Number of frames started.</summary>
    public int Frames { get; private set; }

    /// <summary>Number of sprite submissions.</summary>
    public int DrawCalls { get; private set; }

    /// <summary>Total sprites submitted across all frames.</summary>
    public long SpritesSubmitted { get; private set; }

    /// <summary>Number of textures created.</summary>
    public int TexturesCreated { get; private set; }

    /// <summary>Clear color of the latest frame.</summary>
    public Vector4 LastClearColor { get; private set; }

    /// <summary>Number of render targets created.</summary>
    public int RenderTargetsCreated { get; private set; }

    /// <summary>The render target active for the latest frame; null is the back buffer.</summary>
    public TextureHandle? LastRenderTarget { get; private set; }

    /// <summary>View-projection of the latest sprite submission.</summary>
    public Matrix4x4 LastViewProjection { get; private set; }

    /// <summary>Draw mode of the latest sprite submission.</summary>
    public SpriteDrawMode LastDrawMode { get; private set; }

    /// <summary>Sampler of the latest submission.</summary>
    public TextureFilter Sampler { get; private set; } = TextureFilter.Linear;

    /// <inheritdoc />
    public void SetSampler(TextureFilter filter) => Sampler = filter;

    /// <inheritdoc />
    public void Resize(int width, int height)
    {
        Width = width;
        Height = height;
    }

    /// <inheritdoc />
    public void BeginFrame(Vector4 clearColor)
    {
        Frames++;
        LastClearColor = clearColor;
    }

    /// <inheritdoc />
    public TextureHandle CreateRenderTarget(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        RenderTargetsCreated++;
        return new TextureHandle(RenderTargetsCreated);
    }

    /// <inheritdoc />
    public void SetRenderTarget(TextureHandle? target) => LastRenderTarget = target;

    /// <inheritdoc />
    public TextureHandle CreateTexture(int width, int height, ReadOnlySpan<byte> rgbaPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (rgbaPixels.Length < width * height * 4)
        {
            throw new ArgumentException("Pixel data is smaller than the texture.", nameof(rgbaPixels));
        }

        TexturesCreated++;
        return new TextureHandle(TexturesCreated);
    }

    /// <inheritdoc />
    public void DrawSprites(ReadOnlySpan<SpriteInstance> sprites, Matrix4x4 viewProjection, SpriteDrawMode mode = SpriteDrawMode.Textured)
    {
        DrawCalls++;
        SpritesSubmitted += sprites.Length;
        LastViewProjection = viewProjection;
        LastDrawMode = mode;
    }

    /// <inheritdoc />
    public void EndFrame()
    {
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
