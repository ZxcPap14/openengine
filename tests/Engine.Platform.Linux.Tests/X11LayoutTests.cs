using System.Runtime.InteropServices;
using OpenEngine.Platform.Linux;
using Xunit;

namespace OpenEngine.Platform.Linux.Tests;

/// <summary>
/// Xlib writes into a fixed union and the caller reads the member the type selects. A wrong
/// offset would not fail to compile and would not fail until a Linux machine runs the game, so
/// the layouts are pinned here against the x86_64 ABI.
/// </summary>
public sealed class X11LayoutTests
{
    [Fact]
    public void EventUnionHasTheXlibSize() =>
        Assert.Equal(192, Marshal.SizeOf<X11.XEvent>());

    [Fact]
    public void KeyEventIs96Bytes() =>
        Assert.Equal(96, Marshal.SizeOf<X11.XKeyEvent>());

    [Fact]
    public void KeyEventFieldsSitWhereXlibPutsThem()
    {
        Assert.Equal(24, Marshal.OffsetOf<X11.XKeyEvent>(nameof(X11.XKeyEvent.Display)).ToInt32());
        Assert.Equal(32, Marshal.OffsetOf<X11.XKeyEvent>(nameof(X11.XKeyEvent.Window)).ToInt32());
        Assert.Equal(64, Marshal.OffsetOf<X11.XKeyEvent>(nameof(X11.XKeyEvent.X)).ToInt32());
        Assert.Equal(80, Marshal.OffsetOf<X11.XKeyEvent>(nameof(X11.XKeyEvent.State)).ToInt32());
        Assert.Equal(84, Marshal.OffsetOf<X11.XKeyEvent>(nameof(X11.XKeyEvent.Keycode)).ToInt32());
    }

    [Fact]
    public void ButtonNumberSitsWhereXlibPutsIt() =>
        Assert.Equal(84, Marshal.OffsetOf<X11.XButtonEvent>(nameof(X11.XButtonEvent.Button)).ToInt32());

    [Fact]
    public void ConfigureSizeSitsWhereXlibPutsIt()
    {
        Assert.Equal(56, Marshal.OffsetOf<X11.XConfigureEvent>(nameof(X11.XConfigureEvent.Width)).ToInt32());
        Assert.Equal(60, Marshal.OffsetOf<X11.XConfigureEvent>(nameof(X11.XConfigureEvent.Height)).ToInt32());
    }

    [Fact]
    public void ClientMessageDataSitsWhereXlibPutsIt() =>
        Assert.Equal(56, Marshal.OffsetOf<X11.XClientMessageEvent>(nameof(X11.XClientMessageEvent.Data0)).ToInt32());

    [Fact]
    public void AKeyPressReadsTypeAndKeycodeFromTheSameBytes()
    {
        var raw = new byte[Marshal.SizeOf<X11.XEvent>()];
        MemoryMarshal.Write(raw.AsSpan(0), 2);
        MemoryMarshal.Write(raw.AsSpan(84), 38u);

        var xevent = MemoryMarshal.Read<X11.XEvent>(raw);

        Assert.True(xevent.Type == 2);
        Assert.Equal(38u, xevent.Key.Keycode);
    }
}
