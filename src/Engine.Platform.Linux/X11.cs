using System.Runtime.InteropServices;

namespace OpenEngine.Platform.Linux;

/// <summary>
/// Xlib bindings for the window and input backends.
/// </summary>
/// <remarks>
/// Only the calls the engine needs are bound. The event structs repeat the fields behind the
/// <c>XEvent</c> union: Xlib writes a 192-byte union and the caller reads the member matching
/// <see cref="XEvent.Type"/>. The layouts are the x86_64 ABI, which is the only Linux target
/// the engine builds for; 32-bit Linux would need its own offsets.
/// </remarks>
internal static class X11
{
    /// <summary>Size of the <c>XEvent</c> union on x86_64.</summary>
    internal const int EventSize = 192;

    /// <summary><c>KeyPress</c>.</summary>
    internal const int EventKeyPress = 2;

    /// <summary><c>KeyRelease</c>.</summary>
    internal const int EventKeyRelease = 3;

    /// <summary><c>ButtonPress</c>, including wheel buttons 4 and 5.</summary>
    internal const int EventButtonPress = 4;

    /// <summary><c>ButtonRelease</c>.</summary>
    internal const int EventButtonRelease = 5;

    /// <summary><c>MotionNotify</c>.</summary>
    internal const int EventMotionNotify = 6;

    /// <summary><c>FocusOut</c>.</summary>
    internal const int EventFocusOut = 9;

    /// <summary><c>DestroyNotify</c>.</summary>
    internal const int EventDestroyNotify = 17;

    /// <summary><c>ConfigureNotify</c>, which carries the new window size.</summary>
    internal const int EventConfigureNotify = 22;

    /// <summary><c>ClientMessage</c>, used here for the window-manager close request.</summary>
    internal const int EventClientMessage = 33;

    /// <summary>Events the window asks for: keys, buttons, motion, resize, close, focus loss.</summary>
    internal const long EventMask =
        (1L << 0)   // KeyPressMask
        | (1L << 1) // KeyReleaseMask
        | (1L << 2) // ButtonPressMask
        | (1L << 3) // ButtonReleaseMask
        | (1L << 6) // PointerMotionMask
        | (1L << 17) // StructureNotifyMask
        | (1L << 21); // FocusChangeMask

    [DllImport("libX11.so.6", EntryPoint = "XOpenDisplay")]
    internal static extern nint XOpenDisplay([MarshalAs(UnmanagedType.LPUTF8Str)] string? displayName);

    [DllImport("libX11.so.6")]
    internal static extern int XDefaultScreen(nint display);

    [DllImport("libX11.so.6")]
    internal static extern ulong XRootWindow(nint display, int screen);

    [DllImport("libX11.so.6")]
    internal static extern ulong XCreateSimpleWindow(
        nint display,
        ulong parent,
        int x,
        int y,
        uint width,
        uint height,
        uint borderWidth,
        ulong border,
        ulong background);

    [DllImport("libX11.so.6")]
    internal static extern void XSelectInput(nint display, ulong window, long eventMask);

    [DllImport("libX11.so.6")]
    internal static extern void XStoreName(nint display, ulong window, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport("libX11.so.6")]
    internal static extern ulong XInternAtom(
        nint display,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        [MarshalAs(UnmanagedType.Bool)] bool onlyIfExists);

    [DllImport("libX11.so.6")]
    internal static extern void XSetWMProtocols(nint display, ulong window, ref ulong protocols, int count);

    [DllImport("libX11.so.6")]
    internal static extern void XMapWindow(nint display, ulong window);

    [DllImport("libX11.so.6")]
    internal static extern void XFlush(nint display);

    [DllImport("libX11.so.6")]
    internal static extern int XPending(nint display);

    [DllImport("libX11.so.6")]
    internal static extern int XNextEvent(nint display, out XEvent xevent);

    [DllImport("libX11.so.6")]
    internal static extern ulong XLookupKeysym(ref XKeyEvent keyEvent, int index);

    [DllImport("libX11.so.6")]
    internal static extern unsafe int XLookupString(ref XKeyEvent keyEvent, byte* buffer, int bytes, out ulong keysym, nint compose);

    [DllImport("libX11.so.6")]
    internal static extern void XDestroyWindow(nint display, ulong window);

    [DllImport("libX11.so.6")]
    internal static extern void XCloseDisplay(nint display);

    /// <summary>The <c>XEvent</c> union; the member to read follows <see cref="Type"/>.</summary>
    [StructLayout(LayoutKind.Explicit, Size = EventSize)]
    internal struct XEvent
    {
        /// <summary>Event type, one of the <c>Event*</c> constants.</summary>
        [FieldOffset(0)]
        public int Type;

        /// <summary>Key event fields, valid when <see cref="Type"/> is <see cref="EventKeyPress"/> or <see cref="EventKeyRelease"/>.</summary>
        [FieldOffset(0)]
        public XKeyEvent Key;

        /// <summary>Button event fields, valid for press and release.</summary>
        [FieldOffset(0)]
        public XButtonEvent Button;

        /// <summary>Motion event fields.</summary>
        [FieldOffset(0)]
        public XMotionEvent Motion;

        /// <summary>Configure event fields, valid when <see cref="Type"/> is <see cref="EventConfigureNotify"/>.</summary>
        [FieldOffset(0)]
        public XConfigureEvent Configure;

        /// <summary>Client message fields, valid when <see cref="Type"/> is <see cref="EventClientMessage"/>.</summary>
        [FieldOffset(0)]
        public XClientMessageEvent Client;
    }

    /// <summary><c>XKeyEvent</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct XKeyEvent
    {
        /// <summary>Event type.</summary>
        public int Type;

        /// <summary>Serial number of the last request processed.</summary>
        public ulong Serial;

        /// <summary>True when the event came from a <c>SendEvent</c> call.</summary>
        public int SendEvent;

        /// <summary>Display the event was read from.</summary>
        public nint Display;

        /// <summary>Window the event was reported on.</summary>
        public ulong Window;

        /// <summary>Root window of the screen.</summary>
        public ulong Root;

        /// <summary>Child window that has the focus, if any.</summary>
        public ulong Subwindow;

        /// <summary>Server time in milliseconds.</summary>
        public ulong Time;

        /// <summary>Pointer x in window coordinates.</summary>
        public int X;

        /// <summary>Pointer y in window coordinates.</summary>
        public int Y;

        /// <summary>Pointer x in root coordinates.</summary>
        public int XRoot;

        /// <summary>Pointer y in root coordinates.</summary>
        public int YRoot;

        /// <summary>Modifier state at the time of the event.</summary>
        public uint State;

        /// <summary>Keycode, a hardware code that needs <c>XLookupKeysym</c> to become a symbol.</summary>
        public uint Keycode;

        /// <summary>True when the pointer was on the same screen.</summary>
        public int SameScreen;
    }

    /// <summary><c>XButtonEvent</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct XButtonEvent
    {
        /// <summary>Event type.</summary>
        public int Type;

        /// <summary>Serial number of the last request processed.</summary>
        public ulong Serial;

        /// <summary>True when the event came from a <c>SendEvent</c> call.</summary>
        public int SendEvent;

        /// <summary>Display the event was read from.</summary>
        public nint Display;

        /// <summary>Window the event was reported on.</summary>
        public ulong Window;

        /// <summary>Root window of the screen.</summary>
        public ulong Root;

        /// <summary>Child window that has the focus, if any.</summary>
        public ulong Subwindow;

        /// <summary>Server time in milliseconds.</summary>
        public ulong Time;

        /// <summary>Pointer x in window coordinates.</summary>
        public int X;

        /// <summary>Pointer y in window coordinates.</summary>
        public int Y;

        /// <summary>Pointer x in root coordinates.</summary>
        public int XRoot;

        /// <summary>Pointer y in root coordinates.</summary>
        public int YRoot;

        /// <summary>Modifier state at the time of the event.</summary>
        public uint State;

        /// <summary>Button number; 1 left, 2 middle, 3 right, 4 and 5 wheel.</summary>
        public uint Button;

        /// <summary>True when the pointer was on the same screen.</summary>
        public int SameScreen;
    }

    /// <summary><c>XMotionEvent</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct XMotionEvent
    {
        /// <summary>Event type.</summary>
        public int Type;

        /// <summary>Serial number of the last request processed.</summary>
        public ulong Serial;

        /// <summary>True when the event came from a <c>SendEvent</c> call.</summary>
        public int SendEvent;

        /// <summary>Display the event was read from.</summary>
        public nint Display;

        /// <summary>Window the event was reported on.</summary>
        public ulong Window;

        /// <summary>Root window of the screen.</summary>
        public ulong Root;

        /// <summary>Child window that has the focus, if any.</summary>
        public ulong Subwindow;

        /// <summary>Server time in milliseconds.</summary>
        public ulong Time;

        /// <summary>Pointer x in window coordinates.</summary>
        public int X;

        /// <summary>Pointer y in window coordinates.</summary>
        public int Y;

        /// <summary>Pointer x in root coordinates.</summary>
        public int XRoot;

        /// <summary>Pointer y in root coordinates.</summary>
        public int YRoot;

        /// <summary>Modifier state at the time of the event.</summary>
        public uint State;

        /// <summary>Non-zero when the pointer was in a hint mode; unused.</summary>
        public int IsHint;

        /// <summary>True when the pointer was on the same screen.</summary>
        public int SameScreen;
    }

    /// <summary><c>XConfigureEvent</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct XConfigureEvent
    {
        /// <summary>Event type.</summary>
        public int Type;

        /// <summary>Serial number of the last request processed.</summary>
        public ulong Serial;

        /// <summary>True when the event came from a <c>SendEvent</c> call.</summary>
        public int SendEvent;

        /// <summary>Display the event was read from.</summary>
        public nint Display;

        /// <summary>Window that was reconfigured.</summary>
        public ulong Event;

        /// <summary>Window the event was reported on.</summary>
        public ulong Window;

        /// <summary>New x position.</summary>
        public int X;

        /// <summary>New y position.</summary>
        public int Y;

        /// <summary>New client width.</summary>
        public int Width;

        /// <summary>New client height.</summary>
        public int Height;

        /// <summary>New border width.</summary>
        public int BorderWidth;

        /// <summary>Sibling window above this one, if any.</summary>
        public ulong Above;

        /// <summary>True when the window is in override-redirect mode.</summary>
        public int OverrideRedirect;
    }

    /// <summary><c>XClientMessageEvent</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct XClientMessageEvent
    {
        /// <summary>Event type.</summary>
        public int Type;

        /// <summary>Serial number of the last request processed.</summary>
        public ulong Serial;

        /// <summary>True when the event came from a <c>SendEvent</c> call.</summary>
        public int SendEvent;

        /// <summary>Display the event was read from.</summary>
        public nint Display;

        /// <summary>Window the message was sent to.</summary>
        public ulong Window;

        /// <summary>Atom naming the protocol, <c>WM_DELETE_WINDOW</c> for a close request.</summary>
        public ulong MessageType;

        /// <summary>Data format, 8, 16 or 32 bits are legal; the close request uses 32.</summary>
        public int Format;

        /// <summary>First element of the 32-bit data array, where a close request carries the atom.</summary>
        public nint Data0;
    }
}
