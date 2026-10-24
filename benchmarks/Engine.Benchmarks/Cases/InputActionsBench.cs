using System.Numerics;
using OpenEngine.Contracts.Input;
using OpenEngine.Core.Input;
using OpenEngine.Platform.Windows;

namespace OpenEngine.Benchmarks.Cases;

/// <summary>
/// Measures one action evaluation over 64 actions — half digital with a keyboard and a gamepad
/// source, half axes with a key pair and a stick — plus a full query pass, the input work a game
/// frame does besides the backend's own polling.
/// </summary>
internal sealed class InputActionsBench : BenchCase
{
    private const int Actions = 64;
    private const uint WmKeyDown = 0x0100;

    private Win32InputSource _input = null!;
    private InputActions _actions = null!;
    private readonly bool[] _down = new bool[Actions];
    private readonly bool[] _pressed = new bool[Actions];
    private readonly float[] _values = new float[Actions];

    /// <inheritdoc />
    public override string Name => $"input.actions.{Actions}";

    /// <inheritdoc />
    public override void Setup()
    {
        var map = new InputActionMap();
        for (var i = 0; i < Actions / 2; i++)
        {
            map.Add($"digital{i}").Bind((Key)((int)Key.A + i)).Bind(GamepadButton.A);
        }

        for (var i = 0; i < Actions / 2; i++)
        {
            map.Add($"axis{i}")
                .BindAxis((Key)((int)Key.D0 + i), (Key)((int)Key.D0 + i + 1))
                .BindStick(i % 2 == 0 ? StickAxis.LeftStickX : StickAxis.LeftStickY);
        }

        // No window is needed: the tests feed the source the same synthetic messages. One key
        // stays down so the steady frame reads held state, then Update publishes it once.
        _input = new Win32InputSource();
        _input.ProcessMessage(WmKeyDown, (nint)(ushort)Key.D, 0);
        _input.Update();

        _actions = new InputActions(map);
        _actions.Update(_input);
    }

    /// <inheritdoc />
    public override void Iterate()
    {
        _actions.Update(_input);
        for (var i = 0; i < _actions.Count; i++)
        {
            _down[i] = _actions.IsDown(i);
            _pressed[i] = _actions.WasPressed(i);
            _values[i] = _actions.Value(i);
        }
    }
}
