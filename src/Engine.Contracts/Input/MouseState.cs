using System.Numerics;

namespace OpenEngine.Contracts.Input;

/// <summary>
/// Mouse state for one frame. Positions are in client pixels with the origin at the top-left
/// corner, matching the renderer's Y-down camera space.
/// </summary>
public readonly struct MouseState
{
    /// <summary>Creates a mouse state.</summary>
    /// <param name="position">Cursor position in client pixels.</param>
    /// <param name="delta">Cursor movement since the previous frame, in pixels.</param>
    /// <param name="wheel">Wheel movement since the previous frame, in notches.</param>
    /// <param name="buttons">Bit mask of <see cref="MouseButton"/> values that are down.</param>
    /// <param name="pressed">Bit mask of buttons that went down this frame.</param>
    /// <param name="released">Bit mask of buttons that went up this frame.</param>
    public MouseState(Vector2 position, Vector2 delta, float wheel, uint buttons, uint pressed, uint released)
    {
        Position = position;
        Delta = delta;
        Wheel = wheel;
        Buttons = buttons;
        Pressed = pressed;
        Released = released;
    }

    /// <summary>Cursor position in client pixels.</summary>
    public Vector2 Position { get; }

    /// <summary>Cursor movement since the previous frame.</summary>
    public Vector2 Delta { get; }

    /// <summary>Wheel movement since the previous frame; one notch is <c>1</c>, up is positive.</summary>
    public float Wheel { get; }

    /// <summary>Bit mask of buttons that are down.</summary>
    public uint Buttons { get; }

    /// <summary>Bit mask of buttons that went down this frame.</summary>
    public uint Pressed { get; }

    /// <summary>Bit mask of buttons that went up this frame.</summary>
    public uint Released { get; }

    /// <summary>True when the button is down.</summary>
    public bool IsDown(MouseButton button) => (Buttons & (1u << (int)button)) != 0;

    /// <summary>True when the button went down this frame.</summary>
    public bool WasPressed(MouseButton button) => (Pressed & (1u << (int)button)) != 0;

    /// <summary>True when the button went up this frame.</summary>
    public bool WasReleased(MouseButton button) => (Released & (1u << (int)button)) != 0;
}
