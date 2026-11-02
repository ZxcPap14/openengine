using System.Numerics;
using OpenEngine.Contracts.Input;

namespace OpenEngine.Platform.Linux;

/// <summary>
/// X11 input backend: window events for the keyboard and mouse.
/// </summary>
/// <remarks>
/// Events arrive between <c>PollEvents</c> calls and mutate a live state; <see cref="Update"/>
/// turns that live state into the frame snapshot, so a game never sees half an event batch.
/// <see cref="X11Window"/> forwards its queued events here through <see cref="ProcessEvent"/>.
/// Gamepads are not bound yet: <see cref="GamepadSlotCount"/> is 0, which every consumer already
/// handles as "no pad plugged in".
/// </remarks>
public sealed class X11InputSource : IInputSource
{
    private const int KeyCount = 256;
    private const int KeyWords = KeyCount / 64;
    private const int TextCapacity = 64;
    private const float DefaultDeadzone = 0.24f;

    private readonly ulong[] _liveKeys = new ulong[KeyWords];
    private readonly ulong[] _currentKeys = new ulong[KeyWords];
    private readonly ulong[] _previousKeys = new ulong[KeyWords];

    private readonly char[] _liveText = new char[TextCapacity];
    private readonly char[] _text = new char[TextCapacity];
    private int _liveTextCount;
    private int _textCount;

    private Vector2 _livePosition;
    private Vector2 _position;
    private Vector2 _liveDelta;
    private Vector2 _delta;
    private float _liveWheel;
    private float _wheel;
    private uint _liveButtons;
    private uint _currentButtons;
    private uint _previousButtons;
    private float _deadzone = DefaultDeadzone;

    /// <inheritdoc />
    public int GamepadSlotCount => 0;

    /// <inheritdoc />
    public MouseState Mouse => new(
        _position,
        _delta,
        _wheel,
        _currentButtons,
        _currentButtons & ~_previousButtons,
        _previousButtons & ~_currentButtons);

    /// <inheritdoc />
    public ReadOnlySpan<char> Text => _text.AsSpan(0, _textCount);

    /// <inheritdoc />
    public float GamepadDeadzone
    {
        get => _deadzone;
        set => _deadzone = System.Math.Clamp(value, 0f, 0.9f);
    }

    /// <inheritdoc />
    public void Update()
    {
        for (var i = 0; i < KeyWords; i++)
        {
            _previousKeys[i] = _currentKeys[i];
            _currentKeys[i] = _liveKeys[i];
        }

        _position = _livePosition;
        _delta = _liveDelta;
        _liveDelta = Vector2.Zero;
        _wheel = _liveWheel;
        _liveWheel = 0f;

        _previousButtons = _currentButtons;
        _currentButtons = _liveButtons;

        _textCount = _liveTextCount;
        _liveText.AsSpan(0, _textCount).CopyTo(_text);
        _liveTextCount = 0;
    }

    /// <inheritdoc />
    public bool IsDown(Key key) => IsSet(_currentKeys, (int)key);

    /// <inheritdoc />
    public bool WasPressed(Key key) => IsSet(_currentKeys, (int)key) && !IsSet(_previousKeys, (int)key);

    /// <inheritdoc />
    public bool WasReleased(Key key) => IsSet(_previousKeys, (int)key) && !IsSet(_currentKeys, (int)key);

    /// <inheritdoc />
    public bool IsMouseDown(MouseButton button) => (_currentButtons & (1u << (int)button)) != 0;

    /// <inheritdoc />
    public bool WasMousePressed(MouseButton button)
    {
        var bit = 1u << (int)button;
        return (_currentButtons & bit) != 0 && (_previousButtons & bit) == 0;
    }

    /// <inheritdoc />
    public bool WasMouseReleased(MouseButton button)
    {
        var bit = 1u << (int)button;
        return (_previousButtons & bit) != 0 && (_currentButtons & bit) == 0;
    }

    /// <inheritdoc />
    public GamepadState GetGamepad(int slot) => default;

    /// <summary>Feeds one queued X11 event into the live state.</summary>
    internal unsafe void ProcessEvent(ref X11.XEvent xevent)
    {
        switch (xevent.Type)
        {
            case X11.EventKeyPress:
            case X11.EventKeyRelease:
                var key = X11KeyMap.ToKey(X11.XLookupKeysym(ref xevent.Key, 0));
                if (key != Key.None)
                {
                    SetKey((int)key, xevent.Type == X11.EventKeyPress);
                }

                if (xevent.Type == X11.EventKeyPress)
                {
                    AppendText(ref xevent.Key);
                }

                break;

            case X11.EventFocusOut:
                ClearAll();
                break;

            case X11.EventMotionNotify:
                _liveDelta += new Vector2(xevent.Motion.X - _livePosition.X, xevent.Motion.Y - _livePosition.Y);
                _livePosition = new Vector2(xevent.Motion.X, xevent.Motion.Y);
                break;

            case X11.EventButtonPress:
            case X11.EventButtonRelease:
                var down = xevent.Type == X11.EventButtonPress;
                var steps = X11KeyMap.WheelSteps(xevent.Button.Button);
                if (steps != 0)
                {
                    if (down)
                    {
                        _liveWheel += steps;
                    }

                    break;
                }

                if (X11KeyMap.TryMouseButton(xevent.Button.Button, out var mouseButton))
                {
                    SetButton(mouseButton, down);
                }

                break;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        ClearAll();
        for (var i = 0; i < KeyWords; i++)
        {
            _currentKeys[i] = 0;
            _previousKeys[i] = 0;
        }

        _currentButtons = 0;
        _previousButtons = 0;
        _liveButtons = 0;
        _liveTextCount = 0;
        _textCount = 0;
        _liveDelta = Vector2.Zero;
        _delta = Vector2.Zero;
        _liveWheel = 0f;
        _wheel = 0f;
    }

    private static bool IsSet(ulong[] words, int code) =>
        (uint)code < KeyCount && (words[code >> 6] & (1UL << (code & 63))) != 0;

    private unsafe void AppendText(ref X11.XKeyEvent key)
    {
        if (_liveTextCount >= TextCapacity)
        {
            return;
        }

        var buffer = stackalloc byte[8];
        var length = X11.XLookupString(ref key, buffer, 8, out _, 0);

        // shortcut: XLookupString stops at Latin-1, which covers keyboards and ASCII labels but
        // not IME or non-Latin text; an XIC with Xutf8LookupString replaces it when a game needs that.
        for (var i = 0; i < length && _liveTextCount < TextCapacity; i++)
        {
            _liveText[_liveTextCount++] = (char)buffer[i];
        }
    }

    private void SetKey(int code, bool down)
    {
        if ((uint)code >= KeyCount)
        {
            return;
        }

        var word = code >> 6;
        var bit = 1UL << (code & 63);
        if (down)
        {
            _liveKeys[word] |= bit;
        }
        else
        {
            _liveKeys[word] &= ~bit;
        }
    }

    private void SetButton(MouseButton button, bool down)
    {
        var bit = 1u << (int)button;
        if (down)
        {
            _liveButtons |= bit;
        }
        else
        {
            _liveButtons &= ~bit;
        }
    }

    private void ClearAll()
    {
        Array.Clear(_liveKeys);
        _liveButtons = 0;
        _liveTextCount = 0;
    }
}
