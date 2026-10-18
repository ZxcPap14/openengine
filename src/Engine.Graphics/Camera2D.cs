using System.Numerics;

namespace OpenEngine.Graphics;

/// <summary>
/// Orthographic camera for 2D. World space is Y-down: the top of the screen is smaller Y,
/// which matches typical 2D tools and tile maps.
/// </summary>
public sealed class Camera2D
{
    /// <summary>World point shown at the center of the viewport.</summary>
    public Vector2 Position { get; set; }

    /// <summary>Pixels per world unit. Must be positive.</summary>
    public float Zoom { get; set; } = 1f;

    /// <summary>Snaps the camera to whole pixels, which keeps pixel art crisp.</summary>
    public bool PixelSnap { get; set; } = true;

    /// <summary>Builds the view-projection matrix for a viewport in pixels.</summary>
    public Matrix4x4 CreateViewProjection(int viewportWidth, int viewportHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(viewportWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(viewportHeight);

        if (Zoom <= 0f)
        {
            throw new InvalidOperationException("Camera zoom must be positive.");
        }

        var halfWidth = viewportWidth / (2f * Zoom);
        var halfHeight = viewportHeight / (2f * Zoom);
        var center = PixelSnap ? Snap(Position, Zoom) : Position;

        return Matrix4x4.CreateOrthographicOffCenter(
            center.X - halfWidth,
            center.X + halfWidth,
            center.Y + halfHeight,
            center.Y - halfHeight,
            -1f,
            1f);
    }

    private static Vector2 Snap(Vector2 position, float zoom) =>
        new(System.MathF.Round(position.X * zoom) / zoom, System.MathF.Round(position.Y * zoom) / zoom);
}
