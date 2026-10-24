using System.Numerics;
using OpenEngine.Contracts.Input;

namespace OpenEngine.Core.Tests;

/// <summary>
/// Platform-free input double: tests set keys, mouse and gamepads directly, and
/// <see cref="Update"/> shifts the live state into the frame exactly like the window backend.
/// </summary>
internal sealed class FakeInputSource : IInputSource
{
    private const int KeyCount = 256;

    private readonly bool[] _liveKeys = new bool[KeyCount];
    private readonly bool[] _currentKeys = new bool[KeyCount];
    private readonly bool[] _previousKeys = new bool[KeyCount];
    private readonly GamepadState?[] _gamepads;
    private readonly char[] _text = new char[64];
    private uint _liveButtons;
    private uint _currentButtons;
    private uint _previousButtons;
    private Vector2 _livePosition;
    private Vector2 _position;
    private float _liveWheel;
    private float _wheel;
    private int _textCount;

    public FakeInputSource(int gamepadSlots = 1) => _gamepads = new GamepadState?[gamepadSlots];

    public int GamepadSlotCount => _gamepads.Length;

    public MouseState Mouse => new(
        _position,
        Vector2.Zero,
        _wheel,
        _currentButtons,
        _currentButtons & ~_previousButtons,
        _previousButtons & ~_currentButtons);

    public ReadOnlySpan<char> Text => _text.AsSpan(0, _textCount);

    public float GamepadDeadzone { get; set; } = 0.24f;

    public void Press(Key key)
    {
        if ((uint)key < KeyCount)
        {
            _liveKeys[(int)key] = true;
        }
    }

    public void Release(Key key)
    {
        if ((uint)key < KeyCount)
        {
            _liveKeys[(int)key] = false;
        }
    }

    public void MouseDown(MouseButton button) => _liveButtons |= 1u << (int)button;

    public void MouseUp(MouseButton button) => _liveButtons &= ~(1u << (int)button);

    public void MoveMouse(Vector2 position) => _livePosition = position;

    public void ScrollWheel(float notches) => _liveWheel = notches;

    public void Type(string text)
    {
        foreach (var character in text)
        {
            if (_textCount < _text.Length)
            {
                _text[_textCount++] = character;
            }
        }
    }

    /// <summary>Sets the full snapshot published for a gamepad slot; pass null to disconnect the slot.</summary>
    public void SetGamepad(int slot, GamepadState? state) => _gamepads[slot] = state;

    public void Update()
    {
        Array.Copy(_liveKeys, _currentKeys, KeyCount);
        Array.Copy(_currentKeys, _previousKeys, KeyCount);
        _previousButtons = _currentButtons;
        _currentButtons = _liveButtons;
        _position = _livePosition;
        _wheel = _liveWheel;
        _textCount = 0;
    }

    public bool IsDown(Key key) => (uint)key < KeyCount && _currentKeys[(int)key];

    public bool WasPressed(Key key) => (uint)key < KeyCount && _currentKeys[(int)key] && !_previousKeys[(int)key];

    public bool WasReleased(Key key) => (uint)key < KeyCount && !_currentKeys[(int)key] && _previousKeys[(int)key];

    public bool IsMouseDown(MouseButton button) => (_currentButtons & (1u << (int)button)) != 0;

    public bool WasMousePressed(MouseButton button) => (_currentButtons & ~_previousButtons & (1u << (int)button)) != 0;

    public bool WasMouseReleased(MouseButton button) => (_previousButtons & ~_currentButtons & (1u << (int)button)) != 0;

    public GamepadState GetGamepad(int slot)
    {
        var index = System.Math.Min(System.Math.Max(slot, 0), _gamepads.Length - 1);
        return _gamepads[index]
            ?? new GamepadState(false, Vector2.Zero, Vector2.Zero, 0f, 0f, 0, 0, 0);
    }

    public void Dispose()
    {
    }
}
