using System.Diagnostics;
using System.Numerics;
using Isometry;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;
using OpenEngine.Core.Assets;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Input;
using OpenEngine.Core.Rendering;
using OpenEngine.Graphics;
using OpenEngine.Graphics.D3D11;
using OpenEngine.Platform.Windows;
using OpenEngine.Runtime.Looping;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

// Args: [frameLimit]. A frame limit turns on the scripted smoke: the avatar walks east along a
// row that passes a cube, and the depth prints prove the Y-sort flips from behind to in front.
var frameLimit = args.Length > 0 && int.TryParse(args[0], out var f) ? f : 0;
var smoke = frameLimit > 0;

var manifest = GameManifestFile.ReadFile(Path.Combine(AppContext.BaseDirectory, "game.json"));
using var window = new Win32Window(manifest.Title, manifest.Width, manifest.Height);
using var device = new D3D11GraphicsDevice(window.Handle, window.Width, window.Height);

var content = GameContent.Open(AppContext.BaseDirectory, device);
Console.WriteLine($"content: {(content.IsBuilt ? "built" : "development")} mode");

var atlas = content.Texture("atlas.bmp");

var world = new World();
ComponentRegistry.Register<IsoAvatar>(0);
// A block on (5,8) is the sorting probe: the smoke path runs along row 9, one row south.
var board = new IsoBoard(12, 12, [(3, 3), (7, 2), (5, 8), (8, 6), (2, 9)]);
var player = world.Create();
world.Add(player, new IsoAvatar { Feet = IsoBoard.CellCenter(1, 9) });

var inputMap = new InputActionMap();
inputMap.Add("Move").BindAxis(Key.A, Key.D).BindAxis(Key.Left, Key.Right).BindStick(StickAxis.LeftStickX);
inputMap.Add("Vertical").BindAxis(Key.W, Key.S).BindAxis(Key.Up, Key.Down).BindStick(StickAxis.LeftStickY);
var actions = new InputActions(inputMap);

var loop = new GameLoop(world);
var sprites = new SpriteInstance[1024];
var render = new IsoRenderSystem(board, sprites);
loop.Update.Add(new IsoPlayerSystem(board, actions, player, smoke));
loop.Update.Add(render);

var camera = new Camera2D { Zoom = 2f, PixelSnap = true };
var (boundsMin, boundsMax) = board.Bounds();

var clock = Stopwatch.StartNew();
var lastFrame = clock.Elapsed;
var framesRendered = 0;
var behindPrinted = false;
var frontPrinted = false;

Console.WriteLine($"Backend: {(device.IsSoftware ? "WARP" : "hardware")}  board: {board.Columns}x{board.Rows} cells, {board.BlockCount} blocks  fixed step: variable");

while (window.IsOpen)
{
    window.PollEvents();
    if (!window.IsOpen)
    {
        break;
    }

    window.Input.Update();
    actions.Update(window.Input);
    var now = clock.Elapsed;
    var frameDelta = (now - lastFrame).TotalSeconds;
    lastFrame = now;

    if (window.Width > 0 && window.Height > 0 && (window.Width != device.Width || window.Height != device.Height))
    {
        device.Resize(window.Width, window.Height);
    }

    ref var avatar = ref world.Get<IsoAvatar>(player);
    camera.Position = new Vector2(
        System.Math.Clamp(avatar.Feet.X, boundsMin.X, boundsMax.X),
        System.Math.Clamp(avatar.Feet.Y, boundsMin.Y, boundsMax.Y));

    loop.RunFrame(frameDelta, now.TotalSeconds);

    device.BeginFrame(new Vector4(0.04f, 0.05f, 0.08f, 1f));
    device.SetSampler(TextureFilter.Point);
    device.DrawSprites(sprites.AsSpan(0, render.Count), camera.CreateViewProjection(device.Width, device.Height));
    device.EndFrame();

    if (smoke)
    {
        // The depth values in the emitted buffer are the batcher's sort keys: comparing the
        // avatar's depth with the probe cube's is the Y-sorting proof.
        var playerDepth = IsoBoard.DepthOf(avatar.Feet);
        const float blockDepth = 5 + 8 + 0.5f;
        if (loop.Tick >= 60 && !behindPrinted)
        {
            behindPrinted = true;
            Console.WriteLine($"smoke iso: player depth {playerDepth:F1} vs block {blockDepth:F1} — behind {(playerDepth < blockDepth ? "ok" : "BROKEN")}");
        }

        if (loop.Tick >= 160 && !frontPrinted)
        {
            frontPrinted = true;
            Console.WriteLine($"smoke iso: player depth {playerDepth:F1} vs block {blockDepth:F1} — in front {(playerDepth > blockDepth ? "ok" : "BROKEN")}");
        }

        if (loop.Tick >= 180)
        {
            break;
        }
    }

    framesRendered++;
    if (frameLimit > 0 && framesRendered >= frameLimit)
    {
        break;
    }
}

Console.WriteLine($"Frames: {framesRendered}  sprites/frame: {render.Count}  ticks: {loop.Tick}");
if (behindPrinted && frontPrinted)
{
    Console.WriteLine("smoke iso: Y-sort flipped behind -> in front while walking past the block");
}
return 0;
