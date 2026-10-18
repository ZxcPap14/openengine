namespace OpenEngine.Contracts.Platform;

/// <summary>
/// Native window. Kept behind a contract so SDL3 can replace the Win32 implementation
/// without touching the game loop or the renderer.
/// </summary>
public interface IWindow : IDisposable
{
    /// <summary>Native window handle, passed to the graphics backend.</summary>
    nint Handle { get; }

    /// <summary>Client area width in pixels.</summary>
    int Width { get; }

    /// <summary>Client area height in pixels.</summary>
    int Height { get; }

    /// <summary>False after the user closed the window.</summary>
    bool IsOpen { get; }

    /// <summary>Processes pending window messages without blocking.</summary>
    void PollEvents();
}
