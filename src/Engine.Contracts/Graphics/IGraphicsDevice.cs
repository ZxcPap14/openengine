using System.Numerics;

namespace OpenEngine.Contracts.Graphics;

/// <summary>
/// Output device. One of the few contracts that a module may replace wholesale: the engine
/// talks to this interface and never to D3D11, Vulkan or a null implementation.
/// </summary>
public interface IGraphicsDevice : IDisposable
{
    /// <summary>Back-buffer width in pixels.</summary>
    int Width { get; }

    /// <summary>Back-buffer height in pixels.</summary>
    int Height { get; }

    /// <summary>Recreates the back buffer at a new size.</summary>
    void Resize(int width, int height);

    /// <summary>Starts a frame and clears the back buffer.</summary>
    void BeginFrame(Vector4 clearColor);

    /// <summary>Creates an immutable RGBA8 texture owned by the device.</summary>
    /// <param name="width">Texture width in pixels.</param>
    /// <param name="height">Texture height in pixels.</param>
    /// <param name="rgbaPixels">Row-major RGBA8 pixels, four bytes per pixel.</param>
    TextureHandle CreateTexture(int width, int height, ReadOnlySpan<byte> rgbaPixels);

    /// <summary>
    /// Creates a GPU-sized RGBA8 texture the frame can render into and sprites can sample —
    /// the primitive behind viewports and pixel-perfect upscaling.
    /// </summary>
    /// <param name="width">Target width in pixels.</param>
    /// <param name="height">Target height in pixels.</param>
    TextureHandle CreateRenderTarget(int width, int height);

    /// <summary>
    /// Redirects rendering into a render target; <c>null</c> returns to the back buffer. Every
    /// <see cref="BeginFrame"/> clears and binds the target that is active at that moment.
    /// </summary>
    void SetRenderTarget(TextureHandle? target);

    /// <summary>
    /// Picks the sampler for later submissions. The state survives frames and starts as
    /// <see cref="TextureFilter.Linear" />; <see cref="SpriteDrawMode.SignedDistanceField" />
    /// always samples linearly, because a distance field needs interpolation at any scale.
    /// </summary>
    /// <param name="filter">Sampler to use.</param>
    void SetSampler(TextureFilter filter);

    /// <summary>
    /// Submits sprites for this frame. The device must not keep the span after the call.
    /// </summary>
    /// <param name="sprites">Sprites to draw.</param>
    /// <param name="viewProjection">Screen transform of this submission.</param>
    /// <param name="mode">
    /// How the texture is sampled. <see cref="SpriteDrawMode.SignedDistanceField" /> reads the
    /// red channel as a normalized signed distance (0.5 = glyph edge) and anti-aliases against
    /// it — the mode for SDF font atlases.
    /// </param>
    void DrawSprites(ReadOnlySpan<SpriteInstance> sprites, Matrix4x4 viewProjection, SpriteDrawMode mode = SpriteDrawMode.Textured);

    /// <summary>Presents the frame.</summary>
    void EndFrame();
}
