using OpenEngine.Contracts.Input;
using OpenEngine.Contracts.Platform;

namespace OpenEngine.Platform.Linux;

/// <summary>
/// X11 window behind <see cref="IWindow"/>.
/// </summary>
/// <remarks>
/// A plain <c>XCreateSimpleWindow</c> window: no toolkit, no client-side decorations, and the
/// window manager is asked for no more than a close request (<c>WM_DELETE_WINDOW</c>). Escape
/// closes the window, matching <c>Win32Window</c>, so a sample that runs on both platforms needs
/// no per-platform exit key.
/// </remarks>
public sealed class X11Window : IWindow
{
    private readonly nint _display;
    private readonly ulong _window;
    private ulong _deleteAtom;
    private bool _open;

    /// <summary>Creates and shows a window with the given client size.</summary>
    /// <param name="title">Window title.</param>
    /// <param name="width">Client width in pixels.</param>
    /// <param name="height">Client height in pixels.</param>
    /// <exception cref="InvalidOperationException">The X server could not be reached or the window was not created.</exception>
    public X11Window(string title, int width, int height)
    {
        Width = width;
        Height = height;
        Input = new X11InputSource();

        _display = X11.XOpenDisplay(null);
        if (_display == 0)
        {
            throw new InvalidOperationException("XOpenDisplay failed: no X server is reachable from DISPLAY.");
        }

        var screen = X11.XDefaultScreen(_display);
        _window = X11.XCreateSimpleWindow(
            _display,
            X11.XRootWindow(_display, screen),
            0,
            0,
            (uint)width,
            (uint)height,
            0,
            0,
            0);

        if (_window == 0)
        {
            X11.XCloseDisplay(_display);
            throw new InvalidOperationException("XCreateSimpleWindow failed.");
        }

        X11.XStoreName(_display, _window, title);
        X11.XSelectInput(_display, _window, X11.EventMask);

        _deleteAtom = X11.XInternAtom(_display, "WM_DELETE_WINDOW", false);
        X11.XSetWMProtocols(_display, _window, ref _deleteAtom, 1);
        X11.XMapWindow(_display, _window);
        X11.XFlush(_display);

        _open = true;
    }

    /// <inheritdoc />
    public nint Handle => (nint)_window;

    /// <summary>The X server connection, needed by a graphics backend that creates its own surface.</summary>
    public nint DisplayHandle => _display;

    /// <summary>Keyboard and mouse state fed by this window's events.</summary>
    public X11InputSource Input { get; }

    /// <inheritdoc />
    public int Width { get; private set; }

    /// <inheritdoc />
    public int Height { get; private set; }

    /// <inheritdoc />
    public bool IsOpen => _open;

    /// <inheritdoc />
    public unsafe void PollEvents()
    {
        while (X11.XPending(_display) > 0 && X11.XNextEvent(_display, out var xevent) == 0)
        {
            switch (xevent.Type)
            {
                case X11.EventClientMessage when xevent.Client.MessageType == _deleteAtom:
                case X11.EventDestroyNotify:
                    _open = false;
                    break;

                case X11.EventConfigureNotify:
                    Width = xevent.Configure.Width;
                    Height = xevent.Configure.Height;
                    break;

                case X11.EventKeyPress when X11KeyMap.ToKey(X11.XLookupKeysym(ref xevent.Key, 0)) == Key.Escape:
                    _open = false;
                    break;
            }

            Input.ProcessEvent(ref xevent);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_window != 0)
        {
            X11.XDestroyWindow(_display, _window);
        }

        X11.XCloseDisplay(_display);
        _open = false;
        Input.Dispose();
    }
}
