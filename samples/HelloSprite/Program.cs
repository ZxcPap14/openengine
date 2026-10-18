using System.Diagnostics;
using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Graphics;
using OpenEngine.Graphics.D3D11;
using OpenEngine.Platform.Windows;

// Args: [spriteCount] [frameLimit]
var spriteCount = args.Length > 0 && int.TryParse(args[0], out var s) ? s : 1;
var frameLimit = args.Length > 1 && int.TryParse(args[1], out var f) ? f : 0;

using var window = new Win32Window("Open Engine — Sprites", 1280, 720);
using var device = new D3D11GraphicsDevice(window.Handle, window.Width, window.Height);

var texture = CreateCheckerboard(device, 64, 64, 8);
var sprites = BuildGrid(spriteCount, texture);
var camera = new Camera2D { Position = Vector2.Zero, Zoom = 1f, PixelSnap = false };

Console.WriteLine($"Backend: {(device.IsSoftware ? "WARP" : "hardware")}  sprites: {spriteCount}");

var clock = Stopwatch.StartNew();
var rendered = 0;
var frameTime = TimeSpan.Zero;
var submitTime = TimeSpan.Zero;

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

    var start = clock.Elapsed;
    device.BeginFrame(new Vector4(0.05f, 0.06f, 0.10f, 1f));
    device.DrawSprites(sprites, camera.CreateViewProjection(device.Width, device.Height));
    submitTime += clock.Elapsed - start;
    device.EndFrame();

    frameTime += clock.Elapsed - start;
    rendered++;

    if (frameLimit > 0 && rendered >= frameLimit)
    {
        break;
    }
}

Console.WriteLine($"Frames: {rendered}  draw calls: {device.LastBatchCount}  sprites/frame: {device.LastSpriteCount}");
var frames = System.Math.Max(1, rendered);
Console.WriteLine($"Average submit: {submitTime.TotalMilliseconds / frames:F2} ms, frame: {frameTime.TotalMilliseconds / frames:F2} ms");
return 0;

static SpriteInstance[] BuildGrid(int count, TextureHandle texture)
{
    var sprites = new SpriteInstance[count];
    var columns = (int)System.Math.Ceiling(System.Math.Sqrt(count));
    const float spacing = 24f;
    const float size = 16f;
    var offset = (columns - 1) * spacing * 0.5f;

    for (var i = 0; i < count; i++)
    {
        var x = (i % columns) * spacing - offset;
        var y = (i / columns) * spacing - offset;

        sprites[i] = new SpriteInstance(
            new Vector2(x, y),
            new Vector2(size, size),
            new Vector4(0f, 0f, 1f, 1f),
            texture,
            depth: i * 0.0001f);
    }

    return sprites;
}

static TextureHandle CreateCheckerboard(D3D11GraphicsDevice device, int width, int height, int cell)
{
    var pixels = new byte[width * height * 4];

    for (var y = 0; y < height; y++)
    {
        for (var x = 0; x < width; x++)
        {
            var index = ((y * width) + x) * 4;
            var light = ((x / cell) + (y / cell)) % 2 == 0;

            pixels[index] = (byte)(light ? 240 : 40);
            pixels[index + 1] = (byte)(light ? 170 : 70);
            pixels[index + 2] = (byte)(light ? 60 : 120);
            pixels[index + 3] = 255;
        }
    }

    return device.CreateTexture(width, height, pixels);
}
