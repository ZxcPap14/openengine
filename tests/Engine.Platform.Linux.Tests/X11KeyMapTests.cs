using OpenEngine.Contracts.Input;
using OpenEngine.Platform.Linux;
using Xunit;

namespace OpenEngine.Platform.Linux.Tests;

/// <summary>
/// The keysym table is the only part of the X11 backend that can be checked without a server, so
/// it is checked completely: every branch of the mapping is a claim about what a game reads.
/// </summary>
public sealed class X11KeyMapTests
{
    [Theory]
    [InlineData('a', Key.A)]
    [InlineData('z', Key.Z)]
    [InlineData('A', Key.A)]
    [InlineData('Z', Key.Z)]
    [InlineData('0', Key.D0)]
    [InlineData('9', Key.D9)]
    [InlineData(' ', Key.Space)]
    [InlineData(';', Key.Semicolon)]
    [InlineData('=', Key.Plus)]
    [InlineData('-', Key.Minus)]
    [InlineData(',', Key.Comma)]
    [InlineData('.', Key.Period)]
    [InlineData('/', Key.Slash)]
    [InlineData('\\', Key.Backslash)]
    [InlineData('\'', Key.Apostrophe)]
    [InlineData('`', Key.Tilde)]
    [InlineData('[', Key.LeftBracket)]
    [InlineData(']', Key.RightBracket)]
    public void PrintingKeysymsMapToTheirKey(ulong keysym, Key expected) =>
        Assert.Equal(expected, X11KeyMap.ToKey(keysym));

    [Theory]
    [InlineData(0xFF08, Key.Backspace)]
    [InlineData(0xFF09, Key.Tab)]
    [InlineData(0xFF0D, Key.Enter)]
    [InlineData(0xFF1B, Key.Escape)]
    [InlineData(0xFFFF, Key.Delete)]
    [InlineData(0xFF63, Key.Insert)]
    [InlineData(0xFF50, Key.Home)]
    [InlineData(0xFF57, Key.End)]
    [InlineData(0xFF55, Key.PageUp)]
    [InlineData(0xFF56, Key.PageDown)]
    [InlineData(0xFF51, Key.Left)]
    [InlineData(0xFF52, Key.Up)]
    [InlineData(0xFF53, Key.Right)]
    [InlineData(0xFF54, Key.Down)]
    [InlineData(0xFFE5, Key.CapsLock)]
    [InlineData(0xFF13, Key.Pause)]
    [InlineData(0xFF6B, Key.Pause)]
    public void EditingKeysymsMapToTheirKey(ulong keysym, Key expected) =>
        Assert.Equal(expected, X11KeyMap.ToKey(keysym));

    [Theory]
    [InlineData(0xFFE1)]
    [InlineData(0xFFE2)]
    public void BothShiftKeysReportTheGenericShift(ulong keysym) =>
        Assert.Equal(Key.Shift, X11KeyMap.ToKey(keysym));

    [Theory]
    [InlineData(0xFFE3)]
    [InlineData(0xFFE4)]
    public void BothControlKeysReportTheGenericControl(ulong keysym) =>
        Assert.Equal(Key.Control, X11KeyMap.ToKey(keysym));

    [Theory]
    [InlineData(0xFFE9)]
    [InlineData(0xFFEA)]
    [InlineData(0xFFE7)]
    [InlineData(0xFFE8)]
    public void AltAndMetaReportTheGenericAlt(ulong keysym) =>
        Assert.Equal(Key.Alt, X11KeyMap.ToKey(keysym));

    [Theory]
    [InlineData(0xFFB0, Key.NumPad0)]
    [InlineData(0xFFB5, Key.NumPad5)]
    [InlineData(0xFFB9, Key.NumPad9)]
    [InlineData(0xFFAA, Key.NumPadMultiply)]
    [InlineData(0xFFAB, Key.NumPadAdd)]
    [InlineData(0xFFAD, Key.NumPadSubtract)]
    [InlineData(0xFFAE, Key.NumPadDecimal)]
    [InlineData(0xFFAF, Key.NumPadDivide)]
    public void KeypadKeysymsMapToTheirKey(ulong keysym, Key expected) =>
        Assert.Equal(expected, X11KeyMap.ToKey(keysym));

    [Theory]
    [InlineData(0xFFBE, Key.F1)]
    [InlineData(0xFFC0, Key.F3)]
    [InlineData(0xFFC9, Key.F12)]
    public void FunctionKeysymsMapToTheirKey(ulong keysym, Key expected) =>
        Assert.Equal(expected, X11KeyMap.ToKey(keysym));

    [Theory]
    [InlineData(0u)]
    [InlineData(0xFF20)]
    [InlineData(0x1008FF11)]
    public void UnknownKeysymsReportNone(ulong keysym) =>
        Assert.Equal(Key.None, X11KeyMap.ToKey(keysym));

    [Theory]
    [InlineData(4u, 1)]
    [InlineData(5u, -1)]
    [InlineData(1u, 0)]
    [InlineData(3u, 0)]
    public void WheelButtonsTurnIntoNotches(uint button, int expected) =>
        Assert.Equal(expected, X11KeyMap.WheelSteps(button));

    [Theory]
    [InlineData(1u, MouseButton.Left)]
    [InlineData(2u, MouseButton.Middle)]
    [InlineData(3u, MouseButton.Right)]
    [InlineData(8u, MouseButton.X1)]
    [InlineData(9u, MouseButton.X2)]
    public void ButtonNumbersMapToMouseButtons(uint button, MouseButton expected)
    {
        Assert.True(X11KeyMap.TryMouseButton(button, out var actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(4u)]
    [InlineData(10u)]
    public void WheelAndUnknownButtonsAreNotMouseButtons(uint button) =>
        Assert.False(X11KeyMap.TryMouseButton(button, out _));
}
