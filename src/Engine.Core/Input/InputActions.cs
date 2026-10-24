using System.Numerics;
using OpenEngine.Contracts.Input;

namespace OpenEngine.Core.Input;

/// <summary>
/// Evaluates an <see cref="InputActionMap"/> against one <see cref="IInputSource"/> per frame:
/// the game reads <see cref="IsDown(int)"/> / <see cref="WasPressed(int)"/> /
/// <see cref="WasReleased(int)"/> and axis <see cref="Value(int)"/> by action name or index.
/// </summary>
/// <remarks>
/// Call <see cref="Update"/> once per frame after the input source's own update, then query.
/// Edges are computed at the action level, so a merge of sources reports one press even when
/// two sources go down on the same frame. Evaluation allocates nothing: the state arrays are
/// sized once and the definitions are read in place.
/// </remarks>
public sealed class InputActions
{
    private readonly InputActionMap _map;
    private readonly bool[] _down;
    private readonly bool[] _previousDown;
    private readonly float[] _value;

    /// <summary>Creates an evaluator over the map; later rebinds on the map apply from the next update.</summary>
    public InputActions(InputActionMap map)
    {
        _map = map;
        _down = new bool[map.Count];
        _previousDown = new bool[map.Count];
        _value = new float[map.Count];
    }

    /// <summary>Number of actions, matching the map.</summary>
    public int Count => _map.Count;

    /// <summary>Index of the named action; throws when the name was never added.</summary>
    public int IndexOf(string action) => _map.IndexOf(action);

    /// <summary>Reads the source, updates every action and computes the frame edges.</summary>
    public void Update(IInputSource input)
    {
        for (var i = 0; i < _map.Count; i++)
        {
            var definition = _map.At(i);
            var value = Evaluate(definition, input, out var down);
            if (definition.HasAxisSources)
            {
                down |= value != 0f;
                value = System.Math.Clamp(value, -1f, 1f);
            }
            else
            {
                value = down ? 1f : 0f;
            }

            _previousDown[i] = _down[i];
            _down[i] = down;
            _value[i] = value;
        }
    }

    /// <summary>True when the action is held this frame.</summary>
    public bool IsDown(int index) => _down[index];

    /// <summary>True when the action went down since the previous frame.</summary>
    public bool WasPressed(int index) => _down[index] && !_previousDown[index];

    /// <summary>True when the action went up since the previous frame.</summary>
    public bool WasReleased(int index) => !_down[index] && _previousDown[index];

    /// <summary>Analog value: axis actions report <c>[-1, 1]</c>, digital actions report <c>0</c> or <c>1</c>.</summary>
    public float Value(int index) => _value[index];

    /// <summary>True when the named action is held this frame.</summary>
    public bool IsDown(string action) => IsDown(IndexOf(action));

    /// <summary>True when the named action went down since the previous frame.</summary>
    public bool WasPressed(string action) => WasPressed(IndexOf(action));

    /// <summary>True when the named action went up since the previous frame.</summary>
    public bool WasReleased(string action) => WasReleased(IndexOf(action));

    /// <summary>Analog value of the named action.</summary>
    public float Value(string action) => Value(IndexOf(action));

    private static float Evaluate(InputActionMap.Definition definition, IInputSource input, out bool down)
    {
        down = false;
        var value = 0f;

        foreach (var key in definition.Keys)
        {
            down |= input.IsDown(key);
        }

        foreach (var button in definition.MouseButtons)
        {
            down |= input.IsMouseDown(button);
        }

        foreach (var button in definition.GamepadButtons)
        {
            if (IsAnyPadDown(input, button))
            {
                down = true;
                break;
            }
        }

        foreach (var pair in definition.KeyPairs)
        {
            if (input.IsDown(pair.Negative))
            {
                value -= 1f;
            }

            if (input.IsDown(pair.Positive))
            {
                value += 1f;
            }
        }

        if (definition.Stick != StickAxis.None)
        {
            value += ReadStick(input, definition.Stick);
        }

        return value;
    }

    private static bool IsAnyPadDown(IInputSource input, GamepadButton button)
    {
        for (var slot = 0; slot < input.GamepadSlotCount; slot++)
        {
            if (input.GetGamepad(slot).IsDown(button))
            {
                return true;
            }
        }

        return false;
    }

    private static float ReadStick(IInputSource input, StickAxis axis)
    {
        for (var slot = 0; slot < input.GamepadSlotCount; slot++)
        {
            var pad = input.GetGamepad(slot);
            if (!pad.Connected)
            {
                continue;
            }

            return axis switch
            {
                StickAxis.LeftStickX => pad.LeftStick.X,
                StickAxis.LeftStickY => pad.LeftStick.Y,
                StickAxis.RightStickX => pad.RightStick.X,
                StickAxis.RightStickY => pad.RightStick.Y,
                StickAxis.LeftTrigger => pad.LeftTrigger,
                StickAxis.RightTrigger => pad.RightTrigger,
                _ => 0f,
            };
        }

        return 0f;
    }
}
