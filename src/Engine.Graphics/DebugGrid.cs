using System.Numerics;
using OpenEngine.Contracts.Graphics;

namespace OpenEngine.Graphics;

/// <summary>
/// Debug grid: axis-aligned lines one pixel wide, drawn from a single 1x1 white texture.
/// </summary>
/// <remarks>
/// The grid is pure data and uses the same sprite path as the game, so it also works as a
/// smoke test for the batcher: if the grid is wrong, the coordinates are wrong.
/// </remarks>
public sealed class DebugGrid
{
    /// <summary>Distance between lines in world units.</summary>
    public float CellSize { get; set; } = 64f;

    /// <summary>Line colour; alpha below one keeps the grid readable behind the scene.</summary>
    public Vector4 Color { get; set; } = new(1f, 1f, 1f, 0.10f);

    /// <summary>Upper bound on emitted lines; the cell grows by powers of two until the grid fits.</summary>
    public int MaxLines { get; set; } = 2048;

    /// <summary>
    /// Writes the grid lines for the visible area into <paramref name="destination"/>.
    /// </summary>
    /// <param name="camera">Camera that defines the visible world rectangle.</param>
    /// <param name="viewportWidth">Viewport width in pixels.</param>
    /// <param name="viewportHeight">Viewport height in pixels.</param>
    /// <param name="pixel">1x1 white texture used for every line.</param>
    /// <param name="depth">Sort depth of the lines.</param>
    /// <param name="destination">Destination buffer, one sprite slot per line.</param>
    /// <returns>Number of sprites written.</returns>
    public int Build(
        Camera2D camera,
        int viewportWidth,
        int viewportHeight,
        TextureHandle pixel,
        float depth,
        Span<SpriteInstance> destination)
    {
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(viewportWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(viewportHeight);

        if (camera.Zoom <= 0f)
        {
            throw new InvalidOperationException("Camera zoom must be positive.");
        }

        var halfWidth = viewportWidth / (2f * camera.Zoom);
        var halfHeight = viewportHeight / (2f * camera.Zoom);
        var left = camera.Position.X - halfWidth;
        var right = camera.Position.X + halfWidth;
        var top = camera.Position.Y - halfHeight;
        var bottom = camera.Position.Y + halfHeight;

        var cell = CellSize;
        if (cell <= 0f)
        {
            throw new InvalidOperationException("Grid cell size must be positive.");
        }

        while (LineCount(left, right, cell) + LineCount(top, bottom, cell) > MaxLines)
        {
            cell *= 2f;
        }

        if (LineCount(left, right, cell) + LineCount(top, bottom, cell) > destination.Length)
        {
            return 0;
        }

        // One pixel on screen, in world units.
        var thickness = 1f / camera.Zoom;
        var written = 0;

        for (var x = FirstLine(left, cell); x <= right; x += cell)
        {
            destination[written++] = new SpriteInstance(
                new Vector2(x, top),
                new Vector2(thickness, bottom - top),
                new Vector4(0f, 0f, 1f, 1f),
                pixel,
                depth);
        }

        for (var y = FirstLine(top, cell); y <= bottom; y += cell)
        {
            destination[written++] = new SpriteInstance(
                new Vector2(left, y),
                new Vector2(right - left, thickness),
                new Vector4(0f, 0f, 1f, 1f),
                pixel,
                depth);
        }

        return written;
    }

    private static float FirstLine(float min, float cell) => System.MathF.Ceiling(min / cell) * cell;

    private static int LineCount(float min, float max, float cell) =>
        System.Math.Max(0, (int)System.MathF.Floor((max - FirstLine(min, cell)) / cell) + 1);
}
