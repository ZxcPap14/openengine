using System.Numerics;
using System.Runtime.InteropServices;
using OpenEngine.Contracts.Input;

namespace OpenEngine.Platform.Windows;

/// <summary>
/// Win32 input backend: window messages for the keyboard and mouse, XInput for gamepads.
/// </summary>
/// <remarks>
/// Messages arrive between <c>PollEvents</c> calls and mutate a live state; <see cref="Update"/>
/// turns that live state into the frame snapshot, so a game never sees half an event batch.
/// The Win32 window forwards its messages here through <see cref="ProcessMessage"/>.
/// </remarks>
public sealed class Win32InputSource : IInputSource
{
    /// <summary>Number of polled gamepad slots.</summary>
    public const int MaxGamepads = 4;

    private const int KeyCount = 256;
    private const int KeyWords = KeyCount / 64;
    private const int TextCapacity = 64;
    private const int WheelNotch = 120;
    private const float DefaultDeadzone = 0.24f;
    private const float TriggerThreshold = 30f / 255f;

    private const uint WmKillFocus = 0x0008;
    private const uint WmKeyDown = 0x0100;
    private const uint WmKeyUp = 0x0101;
    private const uint WmChar = 0x0102;
    private const uint WmSysKeyDown = 0x0104;
    private const uint WmSysKeyUp = 0x0105;
    private const uint WmMouseMove = 0x0200;
    private const uint WmLeftButtonDown = 0x0201;
    private const uint WmLeftButtonUp = 0x0202;
    private const uint WmRightButtonDown = 0x0204;
    private const uint WmRightButtonUp = 0x0205;
    private const uint WmMiddleButtonDown = 0x0207;
    private const uint WmMiddleButtonUp = 0x0208;
    private const uint WmMouseWheel = 0x020A;
    private const uint WmXButtonDown = 0x020B;
    private const uint WmXButtonUp = 0x020C;
    private const int XButton1 = 0x0001;
    private const int XButton2 = 0x0002;

    private readonly ulong[] _liveKeys = new ulong[KeyWords];
    private readonly ulong[] _currentKeys = new ulong[KeyWords];
    private readonly ulong[] _previousKeys = new ulong[KeyWords];

    private readonly char[] _liveText = new char[TextCapacity];
    private readonly char[] _text = new char[TextCapacity];
    private int _liveTextCount;
    private int _textCount;

    private readonly GamepadState[] _gamepads = new GamepadState[MaxGamepads];
    private readonly ushort[] _padButtons = new ushort[MaxGamepads];
    private readonly bool _xinputAvailable;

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

    /// <summary>Creates an input source with no window attached; feed it with <see cref="ProcessMessage"/>.</summary>
    public Win32InputSource()
    {
        try
        {
            // 0 = connected, 1167 = ERROR_DEVICE_NOT_CONNECTED; anything else means the API is unusable here.
            _xinputAvailable = XInputGetState(0, out _) is 0 or 1167;
        }
        catch (DllNotFoundException)
        {
            _xinputAvailable = false;
        }
        catch (EntryPointNotFoundException)
        {
            _xinputAvailable = false;
        }
    }

    /// <inheritdoc />
    public int GamepadSlotCount => MaxGamepads;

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

        PollGamepads();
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
    public GamepadState GetGamepad(int slot)
    {
        if ((uint)slot >= MaxGamepads)
        {
            return default;
        }

        return _gamepads[slot];
    }

    /// <summary>Feeds one window message into the live state.</summary>
    /// <param name="message">Win32 message id.</param>
    /// <param name="wParam">First message parameter.</param>
    /// <param name="lParam">Second message parameter.</param>
    public void ProcessMessage(uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case WmKeyDown:
            case WmSysKeyDown:
                SetKey((int)(wParam & 0xFF), true);
                break;

            case WmKeyUp:
            case WmSysKeyUp:
                SetKey((int)(wParam & 0xFF), false);
                break;

            case WmChar:
                AppendChar((char)(wParam & 0xFFFF));
                break;

            case WmKillFocus:
                ClearAll();
                break;

            case WmMouseMove:
                var x = (short)(lParam & 0xFFFF);
                var y = (short)((lParam >> 16) & 0xFFFF);
                _liveDelta += new Vector2(x - _livePosition.X, y - _livePosition.Y);
                _livePosition = new Vector2(x, y);
                break;

            case WmLeftButtonDown:
                SetButton(MouseButton.Left, true);
                break;

            case WmLeftButtonUp:
                SetButton(MouseButton.Left, false);
                break;

            case WmRightButtonDown:
                SetButton(MouseButton.Right, true);
                break;

            case WmRightButtonUp:
                SetButton(MouseButton.Right, false);
                break;

            case WmMiddleButtonDown:
                SetButton(MouseButton.Middle, true);
                break;

            case WmMiddleButtonUp:
                SetButton(MouseButton.Middle, false);
                break;

            case WmXButtonDown:
                SetButton(ExtraButton(wParam), true);
                break;

            case WmXButtonUp:
                SetButton(ExtraButton(wParam), false);
                break;

            case WmMouseWheel:
                _liveWheel += (short)((wParam >> 16) & 0xFFFF) / (float)WheelNotch;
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

    private static MouseButton ExtraButton(nint wParam) =>
        ((wParam >> 16) & 0xFFFF) == XButton2 ? MouseButton.X2 : MouseButton.X1;

    private static bool IsSet(ulong[] words, int code) =>
        (uint)code < KeyCount && (words[code >> 6] & (1UL << (code & 63))) != 0;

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

    private void AppendChar(char value)
    {
        if (_liveTextCount >= TextCapacity)
        {
            return;
        }

        _liveText[_liveTextCount++] = value;
    }

    private void ClearAll()
    {
        Array.Clear(_liveKeys);
        _liveButtons = 0;
        _liveTextCount = 0;
    }

    private void PollGamepads()
    {
        for (var slot = 0; slot < MaxGamepads; slot++)
        {
            var previousButtons = _padButtons[slot];

            if (!_xinputAvailable || XInputGetState((uint)slot, out var state) != 0)
            {
                _padButtons[slot] = 0;
                _gamepads[slot] = default;
                continue;
            }

            var buttons = (GamepadButton)state.Gamepad.Buttons;
            _padButtons[slot] = state.Gamepad.Buttons;

            _gamepads[slot] = new GamepadState(
                connected: true,
                Deadzone(Normalize(state.Gamepad.LeftThumbX), Normalize(state.Gamepad.LeftThumbY)),
                Deadzone(Normalize(state.Gamepad.RightThumbX), Normalize(state.Gamepad.RightThumbY)),
                Trigger(state.Gamepad.LeftTrigger),
                Trigger(state.Gamepad.RightTrigger),
                buttons,
                buttons & ~(GamepadButton)previousButtons,
                (GamepadButton)previousButtons & ~buttons);
        }
    }

    private static float Normalize(short value) =>
        value < 0 ? System.Math.Max(value / 32768f, -1f) : value / 32767f;

    private static float Trigger(byte value)
    {
        var normalized = value / 255f;
        return normalized <= TriggerThreshold ? 0f : (normalized - TriggerThreshold) / (1f - TriggerThreshold);
    }

    private Vector2 Deadzone(float x, float y)
    {
        var stick = new Vector2(x, y);
        var length = stick.Length();
        if (length <= _deadzone)
        {
            return Vector2.Zero;
        }

        var scaled = System.Math.Min((length - _deadzone) / (1f - _deadzone), 1f);
        return stick * (scaled / length);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputGamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short LeftThumbX;
        public short LeftThumbY;
        public short RightThumbX;
        public short RightThumbY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint PacketNumber;
        public XInputGamepad Gamepad;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState(uint index, out XInputState state);
}
