using System.Runtime.InteropServices;
using OpenEngine.Contracts.Platform;

namespace OpenEngine.Platform.Windows;

/// <summary>
/// Win32 window behind <see cref="IWindow"/>.
/// </summary>
/// <remarks>
/// The window uses a pre-registered system class (<c>STATIC</c>) and installs its own window
/// procedure with <c>SetWindowLongPtr</c>. Registering a custom class fails with
/// <c>ERROR_INVALID_PARAMETER</c> in this environment even for a blittable <c>WNDCLASS</c>;
/// the workaround keeps the behaviour identical for the engine and is revisited when the
/// cause is found.
/// </remarks>
public sealed class Win32Window : IWindow
{
    private const uint WsOverlappedWindow = 0x00CF0000;
    private const uint WsVisible = 0x10000000;
    private const uint PmRemove = 0x0001;
    private const int CwUseDefault = unchecked((int)0x80000000);
    private const int GwlWndProc = -4;

    private const uint WmDestroy = 0x0002;
    private const uint WmSize = 0x0005;
    private const uint WmClose = 0x0010;
    private const uint WmKeyDown = 0x0100;
    private const int VkEscape = 0x1B;

    private static readonly WndProcDelegate WndProcCallback = WindowProc;
    private static readonly nint SystemClass = Marshal.StringToHGlobalUni("STATIC");
    private static Win32Window? _current;

    private nint _handle;
    private bool _open;

    /// <summary>Creates and shows a window with the given client size.</summary>
    public Win32Window(string title, int width, int height)
    {
        Width = width;
        Height = height;
        Input = new Win32InputSource();

        var rect = new Rect { Left = 0, Top = 0, Right = width, Bottom = height };
        AdjustWindowRectEx(ref rect, WsOverlappedWindow, false, 0);

        _current = this;
        _handle = CreateWindowEx(
            0,
            SystemClass,
            title,
            WsOverlappedWindow | WsVisible,
            CwUseDefault,
            CwUseDefault,
            rect.Right - rect.Left,
            rect.Bottom - rect.Top,
            0,
            0,
            GetModuleHandle(null),
            0);

        if (_handle == 0)
        {
            throw new InvalidOperationException($"CreateWindowEx failed with error {Marshal.GetLastWin32Error()}.");
        }

        SetWindowLongPtr(_handle, GwlWndProc, Marshal.GetFunctionPointerForDelegate(WndProcCallback));

        ShowWindow(_handle, 1);
        UpdateWindow(_handle);
        _open = true;
    }

    /// <inheritdoc />
    public nint Handle => _handle;

    /// <summary>Keyboard, mouse and gamepad state fed by this window's messages.</summary>
    public Win32InputSource Input { get; }

    /// <inheritdoc />
    public int Width { get; private set; }

    /// <inheritdoc />
    public int Height { get; private set; }

    /// <inheritdoc />
    public bool IsOpen => _open;

    /// <inheritdoc />
    public void PollEvents()
    {
        while (PeekMessage(out var message, 0, 0, 0, PmRemove))
        {
            if (message.Message == 0x0012)
            {
                _open = false;
                return;
            }

            TranslateMessage(ref message);
            DispatchMessage(ref message);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_handle != 0)
        {
            DestroyWindow(_handle);
            _handle = 0;
        }

        _open = false;
        Input.Dispose();
        if (ReferenceEquals(_current, this))
        {
            _current = null;
        }
    }

    private static nint WindowProc(nint hwnd, uint message, nint wParam, nint lParam)
    {
        _current?.Input.ProcessMessage(message, wParam, lParam);

        switch (message)
        {
            case WmSize:
                if (_current is not null)
                {
                    _current.Width = (int)(lParam & 0xFFFF);
                    _current.Height = (int)((lParam >> 16) & 0xFFFF);
                }

                return 0;

            case WmKeyDown when wParam == VkEscape:
                PostMessage(hwnd, WmClose, 0, 0);
                return 0;

            case WmClose:
                DestroyWindow(hwnd);
                return 0;

            case WmDestroy:
                if (_current is not null)
                {
                    _current._open = false;
                }

                PostQuitMessage(0);
                return 0;
        }

        return DefWindowProc(hwnd, message, wParam, lParam);
    }

    private delegate nint WndProcDelegate(nint hwnd, uint message, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public nint Hwnd;
        public uint Message;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public Point Pt;
        public uint LPrivate;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint GetModuleHandle(string? moduleName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowEx(
        uint extendedStyle,
        nint className,
        [MarshalAs(UnmanagedType.LPWStr)] string windowName,
        uint style,
        int x,
        int y,
        int width,
        int height,
        nint parent,
        nint menu,
        nint instance,
        nint parameter);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowLongPtr(nint hwnd, int index, nint newValue);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hwnd, int command);

    [DllImport("user32.dll")]
    private static extern bool UpdateWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool AdjustWindowRectEx(ref Rect rect, uint style, bool menu, uint extendedStyle);

    [DllImport("user32.dll")]
    private static extern nint DefWindowProc(nint hwnd, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool PeekMessage(out Msg message, nint hwnd, uint filterMin, uint filterMax, uint remove);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref Msg message);

    [DllImport("user32.dll")]
    private static extern nint DispatchMessage(ref Msg message);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(nint hwnd, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int exitCode);
}
