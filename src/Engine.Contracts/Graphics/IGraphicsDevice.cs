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

    /// <summary>
    /// Submits sprites for this frame. The device must not keep the span after the call.
    /// </summary>
    void DrawSprites(ReadOnlySpan<SpriteInstance> sprites, Matrix4x4 viewProjection);

    /// <summary>Presents the frame.</summary>
    void EndFrame();
}
