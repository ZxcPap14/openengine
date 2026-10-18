using System.Numerics;

namespace OpenEngine.Contracts.Input;

/// <summary>
/// Gamepad state for one frame. Sticks are already deadzoned and normalized to <c>[-1, 1]</c>;
/// triggers are normalized to <c>[0, 1]</c>.
/// </summary>
public readonly struct GamepadState
{
    /// <summary>Creates a gamepad state.</summary>
    /// <param name="connected">True when a pad is present in this slot.</param>
    /// <param name="leftStick">Left stick, deadzoned.</param>
    /// <param name="rightStick">Right stick, deadzoned.</param>
    /// <param name="leftTrigger">Left trigger, <c>0..1</c>.</param>
    /// <param name="rightTrigger">Right trigger, <c>0..1</c>.</param>
    /// <param name="buttons">Buttons that are down.</param>
    /// <param name="pressed">Buttons that went down this frame.</param>
    /// <param name="released">Buttons that went up this frame.</param>
    public GamepadState(
        bool connected,
        Vector2 leftStick,
        Vector2 rightStick,
        float leftTrigger,
        float rightTrigger,
        GamepadButton buttons,
        GamepadButton pressed,
        GamepadButton released)
    {
        Connected = connected;
        LeftStick = leftStick;
        RightStick = rightStick;
        LeftTrigger = leftTrigger;
        RightTrigger = rightTrigger;
        Buttons = buttons;
        Pressed = pressed;
        Released = released;
    }

    /// <summary>True when a pad is present in this slot.</summary>
    public bool Connected { get; }

    /// <summary>Left stick, deadzoned.</summary>
    public Vector2 LeftStick { get; }

    /// <summary>Right stick, deadzoned.</summary>
    public Vector2 RightStick { get; }

    /// <summary>Left trigger, <c>0..1</c>.</summary>
    public float LeftTrigger { get; }

    /// <summary>Right trigger, <c>0..1</c>.</summary>
    public float RightTrigger { get; }

    /// <summary>Buttons that are down.</summary>
    public GamepadButton Buttons { get; }

    /// <summary>Buttons that went down this frame.</summary>
    public GamepadButton Pressed { get; }

    /// <summary>Buttons that went up this frame.</summary>
    public GamepadButton Released { get; }

    /// <summary>True when the button is down.</summary>
    public bool IsDown(GamepadButton button) => Connected && (Buttons & button) == button;

    /// <summary>True when the button went down this frame.</summary>
    public bool WasPressed(GamepadButton button) => Connected && (Pressed & button) == button;

    /// <summary>True when the button went up this frame.</summary>
    public bool WasReleased(GamepadButton button) => Connected && (Released & button) == button;
}
