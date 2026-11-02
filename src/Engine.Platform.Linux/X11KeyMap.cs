using OpenEngine.Contracts.Input;

namespace OpenEngine.Platform.Linux;

/// <summary>
/// Translates X11 values into the engine's input types: keysyms to <see cref="Key"/>, button
/// numbers to <see cref="MouseButton"/> and wheel notches.
/// </summary>
/// <remarks>
/// Keysyms are layout symbols, so the mapping is by symbol rather than by position. Letters,
/// digits and space keep their Latin-1 value, which is the same number as the Windows virtual
/// key code; everything else is listed here. A side-specific modifier collapses into the generic
/// key (<c>Shift_L</c> and <c>Shift_R</c> both report <see cref="Key.Shift"/>) because that is
/// what the Win32 backend reports, and a game must not behave differently per platform.
/// </remarks>
internal static class X11KeyMap
{
    // Keysym values, from keysymdef.h.
    private const ulong XkBackSpace = 0xFF08;
    private const ulong XkTab = 0xFF09;
    private const ulong XkReturn = 0xFF0D;
    private const ulong XkPause = 0xFF13;
    private const ulong XkEscape = 0xFF1B;
    private const ulong XkHome = 0xFF50;
    private const ulong XkLeftArrow = 0xFF51;
    private const ulong XkUpArrow = 0xFF52;
    private const ulong XkRightArrow = 0xFF53;
    private const ulong XkDownArrow = 0xFF54;
    private const ulong XkPrior = 0xFF55;
    private const ulong XkNext = 0xFF56;
    private const ulong XkEnd = 0xFF57;
    private const ulong XkInsert = 0xFF63;
    private const ulong XkBreak = 0xFF6B;
    private const ulong XkKpMultiply = 0xFFAA;
    private const ulong XkKpAdd = 0xFFAB;
    private const ulong XkKpSubtract = 0xFFAD;
    private const ulong XkKpDecimal = 0xFFAE;
    private const ulong XkKpDivide = 0xFFAF;
    private const ulong XkKp0 = 0xFFB0;
    private const ulong XkFewer = 0xFFBE;
    private const ulong XkCapsLock = 0xFFE5;
    private const ulong XkShiftLeft = 0xFFE1;
    private const ulong XkShiftRight = 0xFFE2;
    private const ulong XkControlLeft = 0xFFE3;
    private const ulong XkControlRight = 0xFFE4;
    private const ulong XkMetaLeft = 0xFFE7;
    private const ulong XkMetaRight = 0xFFE8;
    private const ulong XkAltLeft = 0xFFE9;
    private const ulong XkAltRight = 0xFFEA;
    private const ulong XkDelete = 0xFFFF;

    /// <summary>Maps an X11 keysym to a logical key, or <see cref="Key.None"/> when unbound.</summary>
    internal static Key ToKey(ulong keysym)
    {
        // Letters, digits and space share their value with the Windows virtual-key codes.
        if (keysym is >= 'a' and <= 'z')
        {
            return (Key)(keysym - 0x20);
        }

        if (keysym is >= 'A' and <= 'Z')
        {
            return (Key)keysym;
        }

        if (keysym is >= '0' and <= '9')
        {
            return (Key)keysym;
        }

        if (keysym is >= XkKp0 and <= XkKp0 + 9)
        {
            return (Key)((ulong)Key.NumPad0 + (keysym - XkKp0));
        }

        if (keysym is >= XkFewer and <= XkFewer + 11)
        {
            return (Key)((ulong)Key.F1 + (keysym - XkFewer));
        }

        return keysym switch
        {
            ' ' => Key.Space,
            '\'' => Key.Apostrophe,
            ',' => Key.Comma,
            '-' => Key.Minus,
            '.' => Key.Period,
            '/' => Key.Slash,
            ';' => Key.Semicolon,
            '=' => Key.Plus,
            '[' => Key.LeftBracket,
            '\\' => Key.Backslash,
            ']' => Key.RightBracket,
            '`' => Key.Tilde,
            XkBackSpace => Key.Backspace,
            XkTab => Key.Tab,
            XkReturn => Key.Enter,
            XkEscape => Key.Escape,
            XkDelete => Key.Delete,
            XkInsert => Key.Insert,
            XkHome => Key.Home,
            XkEnd => Key.End,
            XkPrior => Key.PageUp,
            XkNext => Key.PageDown,
            XkLeftArrow => Key.Left,
            XkUpArrow => Key.Up,
            XkRightArrow => Key.Right,
            XkDownArrow => Key.Down,
            XkShiftLeft or XkShiftRight => Key.Shift,
            XkControlLeft or XkControlRight => Key.Control,
            XkAltLeft or XkAltRight or XkMetaLeft or XkMetaRight => Key.Alt,
            XkCapsLock => Key.CapsLock,
            XkPause or XkBreak => Key.Pause,
            XkKpMultiply => Key.NumPadMultiply,
            XkKpAdd => Key.NumPadAdd,
            XkKpSubtract => Key.NumPadSubtract,
            XkKpDecimal => Key.NumPadDecimal,
            XkKpDivide => Key.NumPadDivide,
            _ => Key.None,
        };
    }

    /// <summary>Wheel movement in notches for an X11 button number, or 0 when it is not a wheel.</summary>
    internal static int WheelSteps(uint button) => button switch
    {
        4 => 1,
        5 => -1,
        _ => 0,
    };

    /// <summary>Maps an X11 button number to a mouse button; wheel buttons are not mouse buttons.</summary>
    internal static bool TryMouseButton(uint button, out MouseButton result)
    {
        switch (button)
        {
            case 1:
                result = MouseButton.Left;
                return true;
            case 2:
                result = MouseButton.Middle;
                return true;
            case 3:
                result = MouseButton.Right;
                return true;
            case 8:
                result = MouseButton.X1;
                return true;
            case 9:
                result = MouseButton.X2;
                return true;
            default:
                result = default;
                return false;
        }
    }
}
