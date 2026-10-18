using System.Diagnostics;
using System.Numerics;
using OpenEngine.Graphics.D3D11;
using OpenEngine.Platform.Windows;

// Args: [frameCount]. Zero or missing runs until the window is closed.
var frameLimit = args.Length > 0 && int.TryParse(args[0], out var parsed) ? parsed : 0;

using var window = new Win32Window("Open Engine — Hello Clear", 1280, 720);
using var device = new D3D11GraphicsDevice(window.Handle, window.Width, window.Height);

Console.WriteLine($"Backend: {(device.IsSoftware ? "WARP (software)" : "hardware")}  {device.Width}x{device.Height}");

var clock = Stopwatch.StartNew();
var rendered = 0;

while (window.IsOpen)
{
    window.PollEvents();
    if (!window.IsOpen)
    {
        break;
    }

    if (window.Width > 0 && window.Height > 0 && (window.Width != device.Width || window.Height != device.Height))
    {
        device.Resize(window.Width, window.Height);
    }

    var time = (float)clock.Elapsed.TotalSeconds;
    var pulse = 0.10f + (0.15f * (0.5f + (0.5f * MathF.Sin(time * 2f))));
    device.BeginFrame(new Vector4(pulse, 0.10f, 0.25f, 1f));
    device.EndFrame();

    rendered++;
    if (frameLimit > 0 && rendered >= frameLimit)
    {
        break;
    }
}

Console.WriteLine($"Frames rendered: {rendered}");
return 0;
