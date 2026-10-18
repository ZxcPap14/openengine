namespace OpenEngine.Contracts.Input;

/// <summary>
/// Logical key. Values are Windows virtual-key codes, so the Win32 backend casts directly and
/// a future backend maps its own codes onto the same numbers.
/// </summary>
/// <remarks>
/// Keys are physical positions, not characters: <see cref="Key.A"/> is the key next to Caps Lock
/// on a US layout, whatever letter the active layout prints. Text input is separate
/// (<see cref="IInputSource.Text"/>), because text and keys are different questions.
/// </remarks>
public enum Key : ushort
{
    /// <summary>No key. Never reported as down.</summary>
    None = 0,

    /// <summary>Backspace.</summary>
    Backspace = 0x08,

    /// <summary>Tab.</summary>
    Tab = 0x09,

    /// <summary>Enter, main row.</summary>
    Enter = 0x0D,

    /// <summary>Shift, either side.</summary>
    Shift = 0x10,

    /// <summary>Control, either side.</summary>
    Control = 0x11,

    /// <summary>Alt, either side.</summary>
    Alt = 0x12,

    /// <summary>Pause / break.</summary>
    Pause = 0x13,

    /// <summary>Caps Lock.</summary>
    CapsLock = 0x14,

    /// <summary>Escape.</summary>
    Escape = 0x1B,

    /// <summary>Space.</summary>
    Space = 0x20,

    /// <summary>Page Up.</summary>
    PageUp = 0x21,

    /// <summary>Page Down.</summary>
    PageDown = 0x22,

    /// <summary>End.</summary>
    End = 0x23,

    /// <summary>Home.</summary>
    Home = 0x24,

    /// <summary>Left arrow.</summary>
    Left = 0x25,

    /// <summary>Up arrow.</summary>
    Up = 0x26,

    /// <summary>Right arrow.</summary>
    Right = 0x27,

    /// <summary>Down arrow.</summary>
    Down = 0x28,

    /// <summary>Insert.</summary>
    Insert = 0x2D,

    /// <summary>Delete.</summary>
    Delete = 0x2E,

    /// <summary>Digit 0, top row.</summary>
    D0 = 0x30,

    /// <summary>Digit 1, top row.</summary>
    D1 = 0x31,

    /// <summary>Digit 2, top row.</summary>
    D2 = 0x32,

    /// <summary>Digit 3, top row.</summary>
    D3 = 0x33,

    /// <summary>Digit 4, top row.</summary>
    D4 = 0x34,

    /// <summary>Digit 5, top row.</summary>
    D5 = 0x35,

    /// <summary>Digit 6, top row.</summary>
    D6 = 0x36,

    /// <summary>Digit 7, top row.</summary>
    D7 = 0x37,

    /// <summary>Digit 8, top row.</summary>
    D8 = 0x38,

    /// <summary>Digit 9, top row.</summary>
    D9 = 0x39,

    /// <summary>Letter A.</summary>
    A = 0x41,

    /// <summary>Letter B.</summary>
    B = 0x42,

    /// <summary>Letter C.</summary>
    C = 0x43,

    /// <summary>Letter D.</summary>
    D = 0x44,

    /// <summary>Letter E.</summary>
    E = 0x45,

    /// <summary>Letter F.</summary>
    F = 0x46,

    /// <summary>Letter G.</summary>
    G = 0x47,

    /// <summary>Letter H.</summary>
    H = 0x48,

    /// <summary>Letter I.</summary>
    I = 0x49,

    /// <summary>Letter J.</summary>
    J = 0x4A,

    /// <summary>Letter K.</summary>
    K = 0x4B,

    /// <summary>Letter L.</summary>
    L = 0x4C,

    /// <summary>Letter M.</summary>
    M = 0x4D,

    /// <summary>Letter N.</summary>
    N = 0x4E,

    /// <summary>Letter O.</summary>
    O = 0x4F,

    /// <summary>Letter P.</summary>
    P = 0x50,

    /// <summary>Letter Q.</summary>
    Q = 0x51,

    /// <summary>Letter R.</summary>
    R = 0x52,

    /// <summary>Letter S.</summary>
    S = 0x53,

    /// <summary>Letter T.</summary>
    T = 0x54,

    /// <summary>Letter U.</summary>
    U = 0x55,

    /// <summary>Letter V.</summary>
    V = 0x56,

    /// <summary>Letter W.</summary>
    W = 0x57,

    /// <summary>Letter X.</summary>
    X = 0x58,

    /// <summary>Letter Y.</summary>
    Y = 0x59,

    /// <summary>Letter Z.</summary>
    Z = 0x5A,

    /// <summary>Left Shift.</summary>
    LeftShift = 0xA0,

    /// <summary>Right Shift.</summary>
    RightShift = 0xA1,

    /// <summary>Left Control.</summary>
    LeftControl = 0xA2,

    /// <summary>Right Control.</summary>
    RightControl = 0xA3,

    /// <summary>Left Alt.</summary>
    LeftAlt = 0xA4,

    /// <summary>Right Alt.</summary>
    RightAlt = 0xA5,

    /// <summary>Semicolon, US layout.</summary>
    Semicolon = 0xBA,

    /// <summary>Plus / equals, US layout.</summary>
    Plus = 0xBB,

    /// <summary>Comma, US layout.</summary>
    Comma = 0xBC,

    /// <summary>Minus, US layout.</summary>
    Minus = 0xBD,

    /// <summary>Period, US layout.</summary>
    Period = 0xBE,

    /// <summary>Slash, US layout.</summary>
    Slash = 0xBF,

    /// <summary>Backtick / tilde, US layout.</summary>
    Tilde = 0xC0,

    /// <summary>Left bracket, US layout.</summary>
    LeftBracket = 0xDB,

    /// <summary>Backslash, US layout.</summary>
    Backslash = 0xDC,

    /// <summary>Right bracket, US layout.</summary>
    RightBracket = 0xDD,

    /// <summary>Apostrophe, US layout.</summary>
    Apostrophe = 0xDE,

    /// <summary>Num Pad 0.</summary>
    NumPad0 = 0x60,

    /// <summary>Num Pad 1.</summary>
    NumPad1 = 0x61,

    /// <summary>Num Pad 2.</summary>
    NumPad2 = 0x62,

    /// <summary>Num Pad 3.</summary>
    NumPad3 = 0x63,

    /// <summary>Num Pad 4.</summary>
    NumPad4 = 0x64,

    /// <summary>Num Pad 5.</summary>
    NumPad5 = 0x65,

    /// <summary>Num Pad 6.</summary>
    NumPad6 = 0x66,

    /// <summary>Num Pad 7.</summary>
    NumPad7 = 0x67,

    /// <summary>Num Pad 8.</summary>
    NumPad8 = 0x68,

    /// <summary>Num Pad 9.</summary>
    NumPad9 = 0x69,

    /// <summary>Num Pad multiply.</summary>
    NumPadMultiply = 0x6A,

    /// <summary>Num Pad add.</summary>
    NumPadAdd = 0x6B,

    /// <summary>Num Pad subtract.</summary>
    NumPadSubtract = 0x6D,

    /// <summary>Num Pad decimal.</summary>
    NumPadDecimal = 0x6E,

    /// <summary>Num Pad divide.</summary>
    NumPadDivide = 0x6F,

    /// <summary>F1.</summary>
    F1 = 0x70,

    /// <summary>F2.</summary>
    F2 = 0x71,

    /// <summary>F3.</summary>
    F3 = 0x72,

    /// <summary>F4.</summary>
    F4 = 0x73,

    /// <summary>F5.</summary>
    F5 = 0x74,

    /// <summary>F6.</summary>
    F6 = 0x75,

    /// <summary>F7.</summary>
    F7 = 0x76,

    /// <summary>F8.</summary>
    F8 = 0x77,

    /// <summary>F9.</summary>
    F9 = 0x78,

    /// <summary>F10.</summary>
    F10 = 0x79,

    /// <summary>F11.</summary>
    F11 = 0x7A,

    /// <summary>F12.</summary>
    F12 = 0x7B,
}
