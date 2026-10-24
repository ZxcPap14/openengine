using System.Numerics;

namespace OpenEngine.UI;

/// <summary>Screen corner or center a rectangle is pinned to.</summary>
public enum UiAnchor : byte
{
    /// <summary>Top-left corner.</summary>
    TopLeft,

    /// <summary>Top edge, centered horizontally.</summary>
    TopCenter,

    /// <summary>Top-right corner.</summary>
    TopRight,

    /// <summary>Left edge, centered vertically.</summary>
    CenterLeft,

    /// <summary>Screen center.</summary>
    Center,

    /// <summary>Right edge, centered vertically.</summary>
    CenterRight,

    /// <summary>Bottom-left corner.</summary>
    BottomLeft,

    /// <summary>Bottom edge, centered horizontally.</summary>
    BottomCenter,

    /// <summary>Bottom-right corner.</summary>
    BottomRight,
}

/// <summary>
/// A rectangle in screen pixels, Y down, matching the renderer's space. Pure data: widgets take
/// rectangles from the game, computed here with the anchor helpers.
/// </summary>
public readonly record struct UiRect(int X, int Y, int Width, int Height)
{
    /// <summary>True when the point is inside, edges inclusive.</summary>
    public bool Contains(Vector2 point) =>
        point.X >= X && point.X < X + Width && point.Y >= Y && point.Y < Y + Height;

    /// <summary>A rectangle shrunk by the same margin on all sides.</summary>
    public UiRect Inset(int margin) => new(X + margin, Y + margin, Width - margin * 2, Height - margin * 2);

    /// <summary>A rectangle pinned to an anchor of the screen with a margin from that edge.</summary>
    /// <param name="anchor">Which corner or edge of the screen to pin to.</param>
    /// <param name="screenWidth">Screen width in pixels.</param>
    /// <param name="screenHeight">Screen height in pixels.</param>
    /// <param name="width">Rectangle width.</param>
    /// <param name="height">Rectangle height.</param>
    /// <param name="marginX">Distance to the left or right edge.</param>
    /// <param name="marginY">Distance to the top or bottom edge.</param>
    public static UiRect Anchor(UiAnchor anchor, int screenWidth, int screenHeight, int width, int height, int marginX, int marginY)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegative(marginX);
        ArgumentOutOfRangeException.ThrowIfNegative(marginY);

        var x = anchor switch
        {
            UiAnchor.TopLeft or UiAnchor.CenterLeft or UiAnchor.BottomLeft => marginX,
            UiAnchor.TopCenter or UiAnchor.Center or UiAnchor.BottomCenter => (screenWidth - width) / 2,
            _ => screenWidth - width - marginX,
        };

        var y = anchor switch
        {
            UiAnchor.TopLeft or UiAnchor.TopCenter or UiAnchor.TopRight => marginY,
            UiAnchor.CenterLeft or UiAnchor.Center or UiAnchor.CenterRight => (screenHeight - height) / 2,
            _ => screenHeight - height - marginY,
        };

        return new UiRect(x, y, width, height);
    }

    /// <summary>A rectangle pinned to an anchor of the screen with one margin on all sides.</summary>
    public static UiRect Anchor(UiAnchor anchor, int screenWidth, int screenHeight, int width, int height, int margin) =>
        Anchor(anchor, screenWidth, screenHeight, width, height, margin, margin);
}
