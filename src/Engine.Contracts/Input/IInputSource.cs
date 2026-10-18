using System.Numerics;

namespace OpenEngine.Contracts.Input;

/// <summary>
/// Input for one frame. A backend collects events and publishes an immutable frame snapshot:
/// the game reads keys, mouse and gamepads here and never sees window messages.
/// </summary>
/// <remarks>
/// The expected order in the frame is <c>window.PollEvents()</c>, then <see cref="Update"/>,
/// then the game logic. <see cref="Update"/> moves the current state into history, so
/// <see cref="IsDown"/> reports "held now" and <see cref="WasPressed"/> reports "went down
/// since the previous frame".
/// </remarks>
public interface IInputSource : IDisposable
{
    /// <summary>Number of gamepad slots to poll; slots without a pad report <see cref="GamepadState.Connected"/> = false.</summary>
    int GamepadSlotCount { get; }

    /// <summary>Mouse state for the current frame.</summary>
    MouseState Mouse { get; }

    /// <summary>Characters typed since the previous frame, in UTF-16.</summary>
    /// <remarks>The span is valid until the next <see cref="Update"/>; the buffer is reused.</remarks>
    ReadOnlySpan<char> Text { get; }

    /// <summary>Radial deadzone applied to sticks, in <c>0..1</c>; default is 0.24.</summary>
    float GamepadDeadzone { get; set; }

    /// <summary>Publishes the events collected since the previous call as the current frame.</summary>
    void Update();

    /// <summary>True when the key is held.</summary>
    bool IsDown(Key key);

    /// <summary>True when the key went down since the previous frame.</summary>
    bool WasPressed(Key key);

    /// <summary>True when the key went up since the previous frame.</summary>
    bool WasReleased(Key key);

    /// <summary>True when the mouse button is held.</summary>
    bool IsMouseDown(MouseButton button);

    /// <summary>True when the mouse button went down since the previous frame.</summary>
    bool WasMousePressed(MouseButton button);

    /// <summary>True when the mouse button went up since the previous frame.</summary>
    bool WasMouseReleased(MouseButton button);

    /// <summary>State of the gamepad in the given slot.</summary>
    GamepadState GetGamepad(int slot);
}
