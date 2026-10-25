using System.Numerics;
using OpenEngine.UI;

namespace OpenEngine.Editor;

/// <summary>Pure coordinate math for the editor viewport: pointer pixels to world units and back.</summary>
/// <remarks>
/// The viewport draws the world with its center in the middle of the widget and one scale unit
/// per world unit, Y down — the engine's own orientation. Keeping this pure makes click-selection
/// testable without a device.
/// </remarks>
public static class ViewportMath
{
    /// <summary>Converts a pointer position in window pixels to world coordinates.</summary>
    public static Vector2 ScreenToWorld(Vector2 position, UiRect rect, Vector2 worldCenter, float scale)
    {
        if (!float.IsFinite(scale) || scale <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(scale));
        }

        var center = new Vector2(rect.X + (rect.Width / 2f), rect.Y + (rect.Height / 2f));
        return worldCenter + ((position - center) / scale);
    }

    /// <summary>Converts world coordinates to a window pixel position.</summary>
    public static Vector2 WorldToScreen(Vector2 world, UiRect rect, Vector2 worldCenter, float scale)
    {
        if (!float.IsFinite(scale) || scale <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(scale));
        }

        var center = new Vector2(rect.X + (rect.Width / 2f), rect.Y + (rect.Height / 2f));
        return center + ((world - worldCenter) * scale);
    }
}
