using System.Diagnostics;
using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;
using OpenEngine.Core.ECS;
using OpenEngine.Editor;
using OpenEngine.Editor.Document;
using OpenEngine.Graphics;
using OpenEngine.Graphics.D3D11;
using OpenEngine.Graphics.Text;
using OpenEngine.Platform.Windows;
using OpenEngine.Runtime.Looping;
using OpenEngine.UI;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

// The minimal editor window: document list on the left, buttons, snapshot play.
// Args: [path to a .scene file] [--frames N]; without a path a demo document is built, and
// --frames runs a scripted smoke: play at frame 30, stop at 90, exit at the limit.
var scenePath = args.Length > 0 && args[0] != "--frames" ? args[0] : null;
var frameLimit = 0;
for (var i = 0; i < args.Length - 1; i++)
{
    if (args[i] == "--frames" && int.TryParse(args[i + 1], out var parsed))
    {
        frameLimit = parsed;
    }
}

DemoComponents.Ensure();
var document = scenePath is not null ? LoadDocument(scenePath) : BuildDemoDocument();
var history = new DocumentHistory(document);
PlaySession? play = null;
GameLoop? playLoop = null;

using var window = new Win32Window("Open Engine — Editor", 1280, 720);
using var device = new D3D11GraphicsDevice(window.Handle, window.Width, window.Height);

var fontPath = Path.Combine(AppContext.BaseDirectory, "DejaVuSans.ttf");
using var fontStream = File.OpenRead(fontPath);
var font = FontAtlas.Bake(device, fontStream, 18);
var ui = new UiContext(device.WhiteTexture);
var uiSprites = new SpriteInstance[512];
var textSprites = new SpriteInstance[2048];

var clock = Stopwatch.StartNew();
var lastFrame = clock.Elapsed;
var framesRendered = 0;
var selected = 0;
string status = scenePath is null ? "demo document" : Path.GetFileName(scenePath);

Console.WriteLine("Editor: click a row to select, then Add/Delete/Rename/Undo/Redo; Play/Stop switch play mode. Esc quits.");

while (window.IsOpen)
{
    window.PollEvents();
    if (!window.IsOpen)
    {
        break;
    }

    window.Input.Update();
    var now = clock.Elapsed;
    var frameDelta = (now - lastFrame).TotalSeconds;
    lastFrame = now;

    if (window.Width > 0 && window.Height > 0 && (window.Width != device.Width || window.Height != device.Height))
    {
        device.Resize(window.Width, window.Height);
    }

    if (window.Input.WasPressed(Key.Escape))
    {
        break;
    }

    // Play mode runs the snapshot's loop; the document is not touched while it plays.
    FrameReport report = default;
    if (play is not null)
    {
        report = playLoop!.RunFrame(frameDelta, now.TotalSeconds);
    }

    ui.Begin(window.Input.Mouse, window.Width, window.Height);
    var add = false;
    var delete = false;
    var rename = false;
    var undo = false;
    var redo = false;
    var start = false;
    var stop = false;

    var panel = new UiRect(12, 12, 260, window.Height - 24);
    ui.Rect(panel, new Vector4(0.09f, 0.09f, 0.14f, 0.94f));
    add = ui.Button("add", new UiRect(panel.X + 10, panel.Y + 10, 115, 30), ButtonColor()) || add;
    delete = ui.Button("delete", new UiRect(panel.X + 135, panel.Y + 10, 115, 30), ButtonColor());
    rename = ui.Button("rename", new UiRect(panel.X + 10, panel.Y + 46, 115, 30), ButtonColor());
    undo = ui.Button("undo", new UiRect(panel.X + 135, panel.Y + 46, 55, 30), ButtonColor());
    redo = ui.Button("redo", new UiRect(panel.X + 195, panel.Y + 46, 55, 30), ButtonColor());
    if (play is null)
    {
        start = ui.Button("play", new UiRect(panel.X + 10, panel.Y + 82, 115, 30), PlayColor());
    }
    else
    {
        stop = ui.Button("stop", new UiRect(panel.X + 10, panel.Y + 82, 115, 30), StopColor());
    }

    var listTop = panel.Y + 128;
    for (var i = 0; i < document.Count; i++)
    {
        var id = document.Entities[i];
        var row = new UiRect(panel.X + 8, listTop + (i * 34), panel.Width - 16, 30);
        if (ui.Button($"entity:{id}", row, i == selected ? SelectedColor() : ButtonColor()))
        {
            selected = i;
        }
    }

    if (document.Count > 0)
    {
        selected = Math.Min(selected, document.Count - 1);
        if (delete)
        {
            history.Execute(new DeleteEntityCommand(document.Entities[selected]));
            status = "deleted";
        }

        if (rename)
        {
            var id = document.Entities[selected];
            history.Execute(new RenameEntityCommand(id, $"{document.GetName(id)}*"));
            status = "renamed";
        }
    }

    if (add)
    {
        history.Execute(new AddEntityCommand($"Entity {document.Count + 1}"));
        status = "added";
        selected = document.Count - 1;
    }

    if (undo && history.Undo())
    {
        status = "undo";
    }

    if (redo && history.Redo())
    {
        status = "redo";
    }

    if (start)
    {
        play = PlaySession.Start(document);
        playLoop = new GameLoop(play.World);
        status = "PLAYING";
        Console.WriteLine($"play: {play.World.Count} entities loaded from the document snapshot");
    }

    if (stop)
    {
        var steps = playLoop!.Tick;
        play!.Stop();
        play = null;
        playLoop = null;
        status = "stopped";
        Console.WriteLine($"stop: world discarded after {steps} fixed steps; the document is unchanged");
    }

    if (frameLimit > 0)
    {
        // Scripted smoke: exercise the play path without a human.
        if (framesRendered == 30 && play is null)
        {
            play = PlaySession.Start(document);
            playLoop = new GameLoop(play.World);
            status = "PLAYING";
        }

        if (framesRendered == 90 && play is not null)
        {
            play!.Stop();
            play = null;
            playLoop = null;
            status = "stopped";
        }

        history.Execute(new AddEntityCommand("Smoke"));
        history.Undo();
    }

    var textCount = 0;
    textCount += WriteLabel(font, textSprites, textCount, "Open Engine — Editor", new Vector2(20, panel.Y + 12), TitleColor());
    for (var i = 0; i < document.Count; i++)
    {
        var id = document.Entities[i];
        var label = $"{document.GetName(id)}   ({document.ComponentCount(id)} comp, id {document.GetSceneId(id)})";
        textCount += WriteLabel(font, textSprites, textCount, label, new Vector2(panel.X + 18, listTop + (i * 34) + 8), TextColor());
    }

    var footer = $"entities: {document.Count}   undo depth: {history.Depth}   {status}";
    if (play is not null)
    {
        footer += $"   fixed steps: {report.FixedSteps}/frame";
    }

    textCount += WriteLabel(font, textSprites, textCount, footer, new Vector2(panel.X + panel.Width + 24, 20), TextColor());

    var uiWritten = ui.End(uiSprites);
    device.BeginFrame(new Vector4(0.06f, 0.07f, 0.11f, 1f));
    device.DrawSprites(uiSprites.AsSpan(0, uiWritten), ScreenProjection(window.Width, window.Height));
    device.DrawSprites(textSprites.AsSpan(0, textCount), ScreenProjection(window.Width, window.Height), SpriteDrawMode.SignedDistanceField);
    device.EndFrame();

    framesRendered++;
    if (frameLimit > 0 && framesRendered >= frameLimit)
    {
        break;
    }
}

Console.WriteLine($"Frames: {framesRendered}  entities: {document.Count}  undo depth: {history.Depth}  {status}");
return 0;

static Matrix4x4 ScreenProjection(int width, int height) => new Camera2D
{
    Position = new Vector2(width / 2f, height / 2f),
    Zoom = 1f,
    PixelSnap = false,
}.CreateViewProjection(width, height);

static int WriteLabel(FontAtlas font, SpriteInstance[] destination, int offset, string text, Vector2 position, Vector4 color)
{
    return font.Write(text, position, 1f, color, 0.9f, destination.AsSpan(offset));
}

static SceneDocument LoadDocument(string path)
{
    using var stream = File.OpenRead(path);
    return DocumentSerializer.Read(stream);
}

static SceneDocument BuildDemoDocument()
{
    var document = new SceneDocument();
    var player = document.CreateEntity("Player");
    document.Add(player, new DemoPosition { X = 200f, Y = 300f });
    document.Add(player, new DemoSpin { Speed = 90f, Phase = 0 });
    var coin = document.CreateEntity("Coin");
    document.Add(coin, new DemoPosition { X = 420f, Y = 260f });
    var platform = document.CreateEntity("Platform");
    document.Add(platform, new DemoPosition { X = 640f, Y = 380f });
    return document;
}

static Vector4 ButtonColor() => new(0.22f, 0.24f, 0.33f, 1f);

static Vector4 SelectedColor() => new(0.30f, 0.38f, 0.55f, 1f);

static Vector4 PlayColor() => new(0.25f, 0.55f, 0.30f, 1f);

static Vector4 StopColor() => new(0.75f, 0.30f, 0.25f, 1f);

static Vector4 TitleColor() => new(1f, 0.95f, 0.85f, 1f);

static Vector4 TextColor() => new(0.88f, 0.90f, 0.95f, 1f);

/// <summary>Demo components for the editor sample; ids pinned away from engine ones.</summary>
internal struct DemoPosition
{
    public float X;
    public float Y;
}

internal struct DemoSpin
{
    public float Speed;
    public int Phase;
}

internal static class DemoComponents
{
    static DemoComponents()
    {
        ComponentRegistry.Register<DemoPosition>(61);
        ComponentRegistry.Register<DemoSpin>(62);
    }

    public static void Ensure() { }
}
