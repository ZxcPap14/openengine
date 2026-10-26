using System.Diagnostics;
using System.Numerics;
using OpenEngine.Audio;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;
using OpenEngine.Contracts.Physics;
using OpenEngine.Core.Assets;
using OpenEngine.Core.Input;
using OpenEngine.Core.Rendering;
using OpenEngine.Graphics;
using OpenEngine.Graphics.D3D11;
using OpenEngine.Graphics.Text;
using OpenEngine.Platform.Windows;
using OpenEngine.Runtime.Looping;
using OpenEngine.UI;
using Platformer;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

// Args: [frameLimit]
var frameLimit = args.Length > 0 && int.TryParse(args[0], out var f) ? f : 0;

// The game manifest carries the window settings; the content facade works identically in a
// source checkout (imports Assets/ on the fly) and in a built folder (reads Content/).
var manifest = GameManifestFile.ReadFile(Path.Combine(AppContext.BaseDirectory, "game.json"));
using var window = new Win32Window(manifest.Title, manifest.Width, manifest.Height);
using var device = new D3D11GraphicsDevice(window.Handle, window.Width, window.Height);

var content = GameContent.Open(AppContext.BaseDirectory, device);
Console.WriteLine($"content: {(content.IsBuilt ? "built" : "development")} mode");

var atlas = content.Texture("atlas.bmp");
var map = GameSetup.BuildMap(atlas);
var renderer = new TilemapRenderer();
var uiSprites = new SpriteInstance[256];
var textSprites = new SpriteInstance[1024];
var camera = new Camera2D { Zoom = 2f, PixelSnap = true };

using var fontStream = new MemoryStream(content.File("DejaVuSans.ttf"), writable: false);
var font = FontAtlas.Bake(device, fontStream, 20);
var ui = new UiContext(device.WhiteTexture);

// Audio is optional: without an endpoint the game stays silent instead of failing.
Sfx? sfx = null;
if (WasapiAudioDevice.TryCreate(out var audioDevice, out var audioError))
{
    sfx = new Sfx(audioDevice!, content);
    Console.WriteLine($"audio: {audioDevice!.SampleRate} Hz");
}
else
{
    Console.WriteLine($"audio: no endpoint ({audioError?.GetType().Name})");
}

using var audio = audioDevice;

// The game reads actions, not keys; the jump goes through the action buffer, so a press slightly
// before landing still fires on landing.
var inputMap = new InputActionMap();
inputMap.Add("Move").BindAxis(Key.A, Key.D).BindAxis(Key.Left, Key.Right).BindStick(StickAxis.LeftStickX);
inputMap.Add("Jump").Bind(Key.Space).Bind(Key.W).Bind(Key.Up).Bind(GamepadButton.A);
var actions = new InputActions(inputMap);
var buffer = new ActionBuffer(actions);

// Everything that runs a frame — world, bodies, systems — is built the same way for a fresh run
// and for a restored save.
var savePath = Path.Combine(AppContext.BaseDirectory, "platformer-save.scene");
var setup = GameSetup.Create(map, actions, buffer, sfx, savePath);
var strings = GameStrings.Create(content);
var sprites = setup.Sprites;
var loop = setup.Loop;

var clock = Stopwatch.StartNew();
var lastFrame = clock.Elapsed;
var framesRendered = 0;
var alpha = 1f;
var runTime = TimeSpan.Zero;

Console.WriteLine($"Backend: {(device.IsSoftware ? "WARP" : "hardware")}  map: {map.Width}x{map.Height} tiles  bodies: {setup.Physics.BodyCount}  fixed step: 1/60 s");
Console.WriteLine("A/D or arrows: move, Space/W/Up or gamepad A: jump, L: ru/en, Esc: quit");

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

    var playerState = setup.Physics.GetState(setup.PlayerHandle);
    FollowCamera(camera, playerState.InterpolatePosition(alpha), map, device.Width, device.Height);

    var halfWidth = device.Width / (2f * camera.Zoom);
    var halfHeight = device.Height / (2f * camera.Zoom);
    var viewMin = new Vector2(camera.Position.X - halfWidth, camera.Position.Y - halfHeight);
    var viewMax = new Vector2(camera.Position.X + halfWidth, camera.Position.Y + halfHeight);

    setup.Emit.Offset = renderer.Build(map, Vector2.Zero, viewMin, viewMax, 0f, sprites);
    var report = loop.RunFrame(frameDelta, now.TotalSeconds);
    alpha = (float)report.Alpha;

    ref var gameState = ref setup.World.Get<GameState>(setup.Game);
    if (gameState.Phase == GamePhase.Playing)
    {
        runTime += TimeSpan.FromSeconds(frameDelta);
    }

    // HUD and screens are immediate-mode UI in screen space; the world keeps its own camera.
    if (window.Input.WasPressed(Key.L))
    {
        strings.Locale = strings.Locale == GameStrings.Russian ? GameStrings.English : GameStrings.Russian;
    }

    ui.Begin(window.Input.Mouse, window.Width, window.Height);
    var restart = false;
    UiRect? screenPanel = null;
    if (gameState.Phase == GamePhase.Playing)
    {
        ui.ProgressBar(new UiRect(12, 12, 120, 14), gameState.Health / 3f, new Vector4(0.85f, 0.25f, 0.25f, 1f));
    }
    else
    {
        var panel = UiRect.Anchor(UiAnchor.Center, window.Width, window.Height, 340, 150, 0);
        screenPanel = panel;
        ui.Rect(panel, new Vector4(0.08f, 0.08f, 0.14f, 0.92f));
        restart = ui.Button("restart", new UiRect(panel.X + 80, panel.Y + 96, panel.Width - 160, 34), new Vector4(0.9f, 0.55f, 0.2f, 1f));
    }

    var textCount = 0;
    textCount += WriteLabel(font, textSprites, textCount, strings.Get(GameStrings.Score, gameState.Score), new Vector2(12, 34), new Vector4(1f, 0.95f, 0.85f, 1f));
    textCount += WriteLabel(font, textSprites, textCount, strings.Get(GameStrings.Time, runTime.TotalSeconds), new Vector2(12, 58), new Vector4(0.8f, 0.85f, 0.95f, 1f));
    if (setup.Feedback.SavedTimer > 0f)
    {
        // The feedback subscriber owns the flash; the HUD only reads how long is left.
        var savedAlpha = System.Math.Min(1f, setup.Feedback.SavedTimer / 0.5f);
        textCount += WriteLabel(font, textSprites, textCount, strings.Get(GameStrings.Saved), new Vector2(12, 82), new Vector4(0.45f, 0.9f, 0.55f, savedAlpha));
    }

    if (screenPanel is { } screen)
    {
        var died = gameState.Phase == GamePhase.Died;
        var title = died ? strings.Get(GameStrings.Died) : strings.Get(GameStrings.Won);
        var titleColor = died ? new Vector4(0.95f, 0.4f, 0.35f, 1f) : new Vector4(0.45f, 0.9f, 0.55f, 1f);
        var subtitle = died
            ? strings.Get(GameStrings.RestartHint)
            : strings.Get(GameStrings.WinStats, gameState.Score, $"{runTime.TotalSeconds:F1}");
        textCount += WriteCentered(font, textSprites, textCount, title, screen.X + (screen.Width / 2), screen.Y + 26, titleColor);
        textCount += WriteCentered(font, textSprites, textCount, subtitle, screen.X + (screen.Width / 2), screen.Y + 58, new Vector4(0.9f, 0.93f, 1f, 1f));
        textCount += WriteCentered(font, textSprites, textCount, strings.Get(GameStrings.Restart), screen.X + (screen.Width / 2), screen.Y + 104, new Vector4(0.15f, 0.08f, 0.02f, 1f));
    }

    var uiWritten = ui.End(uiSprites);

    device.BeginFrame(new Vector4(0.05f, 0.06f, 0.10f, 1f));
    device.DrawSprites(sprites.AsSpan(0, setup.Emit.Offset + setup.Emit.Count), camera.CreateViewProjection(device.Width, device.Height));
    device.DrawSprites(uiSprites.AsSpan(0, uiWritten), ScreenProjection(window.Width, window.Height));
    device.DrawSprites(textSprites.AsSpan(0, textCount), ScreenProjection(window.Width, window.Height), SpriteDrawMode.SignedDistanceField);
    device.EndFrame();

    if (gameState.SaveRequested)
    {
        gameState.SaveRequested = false;
        using var saveStream = File.Create(savePath);
        setup.Store.Save(setup.World, saveStream);
    }

    if (restart)
    {
        // A soft restart: health and the clock reset, collected coins stay collected.
        gameState.Health = 3;
        gameState.Phase = GamePhase.Playing;
        setup.Physics.SetState(setup.PlayerHandle, new BodyState(gameState.Checkpoint, 0f, Vector2.Zero, 0f, gameState.Checkpoint, 0f));
        runTime = TimeSpan.Zero;
    }

    framesRendered++;
    if (frameLimit > 0 && framesRendered >= frameLimit)
    {
        break;
    }
}

Console.WriteLine($"Frames: {framesRendered}  sprites/frame: {device.LastSpriteCount}  fixed steps: {loop.Tick}  dropped: {loop.DroppedSteps}");
var profile = setup.Profiler.Report();
Console.WriteLine(
    $"profiler: frame p50 {profile.FrameP50Ms:F2} ms, p99 {profile.FrameP99Ms:F2} ms (budget 20), " +
    $"alloc p99 {profile.FrameAllocP99Bytes:F0} B, " +
    $"modules: {string.Join(", ", profile.Modules.Select(module => $"{module.Module} {module.Ms:F2} ms"))}");
return 0;

static Matrix4x4 ScreenProjection(int width, int height) => new Camera2D
{
    Position = new Vector2(width / 2f, height / 2f),
    Zoom = 1f,
    PixelSnap = false,
}.CreateViewProjection(width, height);

static void FollowCamera(Camera2D camera, Vector2 target, Tilemap map, int viewportWidth, int viewportHeight)
{
    var halfWidth = viewportWidth / (2f * camera.Zoom);
    var halfHeight = viewportHeight / (2f * camera.Zoom);
    var size = map.PixelSize;

    camera.Position = new Vector2(
        System.Math.Clamp(target.X, halfWidth, System.Math.Max(halfWidth, size.X - halfWidth)),
        System.Math.Clamp(target.Y, halfHeight, System.Math.Max(halfHeight, size.Y - halfHeight)));
}

static int WriteLabel(FontAtlas font, SpriteInstance[] destination, int offset, string text, Vector2 position, Vector4 color)
{
    return font.Write(text, position, 1f, color, 0.9f, destination.AsSpan(offset));
}

static int WriteCentered(FontAtlas font, SpriteInstance[] destination, int offset, string text, int centerX, int top, Vector4 color)
{
    var size = font.Measure(text, 1f);
    var position = new Vector2(centerX - (size.X / 2f), top);
    return font.Write(text, position, 1f, color, 0.9f, destination.AsSpan(offset));
}
