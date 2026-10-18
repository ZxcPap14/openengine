using OpenEngine.Contracts.Input;
using OpenEngine.Platform.Windows;
using Xunit;

namespace OpenEngine.Platform.Windows.Tests;

/// <summary>
/// Input is testable without a window: the backend takes raw Win32 messages, so the tests feed
/// the same numbers the window procedure would.
/// </summary>
public sealed class Win32InputSourceTests
{
    private const uint WmKeyDown = 0x0100;
    private const uint WmKeyUp = 0x0101;
    private const uint WmChar = 0x0102;
    private const uint WmKillFocus = 0x0008;
    private const uint WmMouseMove = 0x0200;
    private const uint WmLeftButtonDown = 0x0201;
    private const uint WmLeftButtonUp = 0x0202;
    private const uint WmMouseWheel = 0x020A;

    private static nint KeyMessage(Key key) => (nint)(ushort)key;

    private static nint MousePosition(int x, int y) => (nint)((y << 16) | (x & 0xFFFF));

    [Fact]
    public void KeyPressIsReportedForOneFrame()
    {
        using var input = new Win32InputSource();

        input.ProcessMessage(WmKeyDown, KeyMessage(Key.Space), 0);
        input.Update();

        Assert.True(input.IsDown(Key.Space));
        Assert.True(input.WasPressed(Key.Space));
        Assert.False(input.WasReleased(Key.Space));

        input.Update();

        Assert.True(input.IsDown(Key.Space));
        Assert.False(input.WasPressed(Key.Space));
    }

    [Fact]
    public void KeyUpIsReportedAfterRelease()
    {
        using var input = new Win32InputSource();

        input.ProcessMessage(WmKeyDown, KeyMessage(Key.A), 0);
        input.Update();
        input.ProcessMessage(WmKeyUp, KeyMessage(Key.A), 0);
        input.Update();

        Assert.False(input.IsDown(Key.A));
        Assert.True(input.WasReleased(Key.A));
        Assert.False(input.WasPressed(Key.A));
    }

    [Fact]
    public void AutoRepeatDoesNotProduceExtraPresses()
    {
        using var input = new Win32InputSource();

        input.ProcessMessage(WmKeyDown, KeyMessage(Key.W), 0);
        input.Update();

        input.ProcessMessage(WmKeyDown, KeyMessage(Key.W), 0);
        input.Update();

        Assert.True(input.IsDown(Key.W));
        Assert.False(input.WasPressed(Key.W));
    }

    [Fact]
    public void FocusLossReleasesEverything()
    {
        using var input = new Win32InputSource();

        input.ProcessMessage(WmKeyDown, KeyMessage(Key.D), 0);
        input.ProcessMessage(WmLeftButtonDown, 1, 0);
        input.Update();

        input.ProcessMessage(WmKillFocus, 0, 0);
        input.Update();

        Assert.False(input.IsDown(Key.D));
        Assert.True(input.WasReleased(Key.D));
        Assert.False(input.IsMouseDown(MouseButton.Left));
    }

    [Fact]
    public void UnknownKeyCodeIsIgnored()
    {
        using var input = new Win32InputSource();

        input.ProcessMessage(WmKeyDown, 0x1FF, 0);
        input.Update();

        Assert.DoesNotContain(
            Enum.GetValues<Key>(),
            key => key != Key.None && input.IsDown(key));
    }

    [Fact]
    public void MouseMovementAccumulatesIntoSingleFrameDelta()
    {
        using var input = new Win32InputSource();

        input.ProcessMessage(WmMouseMove, 0, MousePosition(10, 20));
        input.ProcessMessage(WmMouseMove, 0, MousePosition(25, 14));
        input.Update();

        Assert.Equal(25f, input.Mouse.Position.X);
        Assert.Equal(14f, input.Mouse.Position.Y);
        Assert.Equal(25f, input.Mouse.Delta.X);
        Assert.Equal(14f, input.Mouse.Delta.Y);

        input.Update();
        Assert.Equal(0f, input.Mouse.Delta.X);
    }

    [Fact]
    public void MouseButtonsTrackPressAndRelease()
    {
        using var input = new Win32InputSource();

        input.ProcessMessage(WmLeftButtonDown, 1, 0);
        input.Update();
        Assert.True(input.IsMouseDown(MouseButton.Left));
        Assert.True(input.WasMousePressed(MouseButton.Left));

        input.ProcessMessage(WmLeftButtonUp, 0, 0);
        input.Update();
        Assert.False(input.IsMouseDown(MouseButton.Left));
        Assert.True(input.WasMouseReleased(MouseButton.Left));
    }

    [Fact]
    public void WheelIsMeasuredInNotches()
    {
        using var input = new Win32InputSource();

        var delta = (nint)(120 << 16);
        input.ProcessMessage(WmMouseWheel, delta, 0);
        input.Update();

        Assert.Equal(1f, input.Mouse.Wheel);

        input.Update();
        Assert.Equal(0f, input.Mouse.Wheel);
    }

    [Fact]
    public void TypedCharactersSurviveUntilNextUpdate()
    {
        using var input = new Win32InputSource();

        input.ProcessMessage(WmChar, 'a', 0);
        input.ProcessMessage(WmChar, 'b', 0);
        input.Update();

        Assert.Equal("ab", input.Text.ToString());

        input.Update();
        Assert.Equal(string.Empty, input.Text.ToString());
    }

    [Fact]
    public void TypedTextBufferDoesNotGrowWithoutBound()
    {
        using var input = new Win32InputSource();

        for (var i = 0; i < 500; i++)
        {
            input.ProcessMessage(WmChar, 'x', 0);
        }

        input.Update();
        Assert.Equal(64, input.Text.Length);
    }

    [Fact]
    public void DeadzoneIsClampedToSaneRange()
    {
        using var input = new Win32InputSource();

        input.GamepadDeadzone = 5f;
        Assert.Equal(0.9f, input.GamepadDeadzone);

        input.GamepadDeadzone = -1f;
        Assert.Equal(0f, input.GamepadDeadzone);
    }

    [Fact]
    public void MissingGamepadSlotReportsDisconnected()
    {
        using var input = new Win32InputSource();

        Assert.Equal(4, input.GamepadSlotCount);
        Assert.False(input.GetGamepad(0).Connected);
        Assert.False(input.GetGamepad(3).Connected);
        Assert.False(input.GetGamepad(99).Connected);
        Assert.False(input.GetGamepad(-1).Connected);
    }
}
