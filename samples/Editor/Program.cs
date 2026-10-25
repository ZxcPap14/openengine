using System.Diagnostics;
using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;
using OpenEngine.Core.Assets;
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

// The editor window: hierarchy on the left, inspector on the right, viewport in the middle.
// Args: [path to a .scene file] [--frames N]; without a path a demo document is built, and
// --frames runs a scripted smoke: rename, component edit, play, click-select, stop, exit.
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
var font = FontAtlas.Bake(device, fontStream, 16);
var ui = new UiContext(device.WhiteTexture, 4096);
float MeasureText(ReadOnlySpan<char> text) => font.Measure(text, 1f).X;
var uiSprites = new SpriteInstance[4096];
var textSprites = new SpriteInstance[8192];
var worldSprites = new SpriteInstance[256];

// The asset pipeline: scan Assets/, import through the cache, load the demo texture.
// Library/ is disposable cache, .meta files carry the asset identity.
var assetsRoot = Path.Combine(AppContext.BaseDirectory, "Assets");
var libraryRoot = Path.Combine(AppContext.BaseDirectory, "Library");
var database = new AssetDatabase(assetsRoot);
database.Scan();
var library = new AssetLibrary(libraryRoot, device);
var importers = new Dictionary<string, IAssetImporter> { ["texture"] = new TextureBmpImporter() };
var importReport = library.ImportAll(database, importers);
Console.WriteLine($"assets: {database.Count} found, {importReport.Imported} imported, {importReport.CacheHits} cache hits");

TextureHandle demoTexture = device.WhiteTexture;
if (database.Entries.FirstOrDefault(entry => entry.Path.EndsWith("demo.bmp", StringComparison.OrdinalIgnoreCase)) is { } demoEntry)
{
    demoTexture = library.LoadTexture(database, demoEntry.Id);
    DemoSprite.TextureAssetDefault = demoEntry.Id;
    for (var i = 0; i < document.Count; i++)
    {
        var id = document.Entities[i];
        if (document.TryGet<DemoSprite>(id, out var sprite))
        {
            sprite.TextureAsset = DemoSprite.TextureAssetDefault;
            document.Set(id, sprite);
        }
    }
}
else
{
    Console.WriteLine("assets: demo.bmp is missing; the viewport falls back to debug quads");
}

const int RowHeight = 28;
const int FieldHeight = 24;
const int PickRadius = 14;

var clock = Stopwatch.StartNew();
var lastFrame = clock.Elapsed;
var framesRendered = 0;
var hierarchyScroll = 0f;
var inspectorScroll = 0f;
var inspectorExtent = 0f;
var renaming = false;
var renameText = string.Empty;
var renameCaret = 0;
// Field drafts, keyed "componentId:fieldIndex": the inspector edits text and applies on Enter.
var fieldDrafts = new Dictionary<string, string>();
var selected = 0;
string status = scenePath is null ? "demo document" : Path.GetFileName(scenePath);

TextureHandle viewportTarget = default;
var viewportWidth = 0;
var viewportHeight = 0;

Console.WriteLine("Editor: hierarchy left, inspector right, viewport center. Rename edits in place; field edits apply on Enter. Esc quits.");

while (window.IsOpen)
{
    window.PollEvents();
    if (!window.IsOpen)
    {
        break;
    }

    window.Input.Update();
    var input = window.Input;
    var now = clock.Elapsed;
    var frameDelta = (now - lastFrame).TotalSeconds;
    lastFrame = now;

    if (window.Width > 0 && window.Height > 0 && (window.Width != device.Width || window.Height != device.Height))
    {
        device.Resize(window.Width, window.Height);
    }

    if (input.WasPressed(Key.Escape))
    {
        break;
    }

    var keys = new TextFieldKeys(
        Backspace: input.WasPressed(Key.Backspace),
        Delete: input.WasPressed(Key.Delete),
        Left: input.WasPressed(Key.Left),
        Right: input.WasPressed(Key.Right),
        Home: input.WasPressed(Key.Home),
        End: input.WasPressed(Key.End),
        Enter: input.WasPressed(Key.Enter));

    // Play mode runs the snapshot's loop; the document is not touched while it plays.
    if (play is not null)
    {
        playLoop!.RunFrame(frameDelta, now.TotalSeconds);
    }

    var leftPanel = new UiRect(12, 12, 240, window.Height - 24);
    var rightPanel = new UiRect(window.Width - 272, 12, 260, window.Height - 24);
    var viewport = new UiRect(leftPanel.X + leftPanel.Width + 12, 12, rightPanel.X - leftPanel.Width - 36, window.Height - 24);

    if (viewport.Width != viewportWidth || viewport.Height != viewportHeight)
    {
        // The target is recreated, not resized: it is an editor-owned debug view, a fresh
        // allocation per window resize is fine.
        viewportTarget = device.CreateRenderTarget(viewport.Width, viewport.Height);
        viewportWidth = viewport.Width;
        viewportHeight = viewport.Height;
    }

    // ---- Viewport render: textured quads where the entity has a sprite, debug quads otherwise.
    var worldCount = 0;
    if (play is not null)
    {
        foreach (var chunk in play.World.Query<DemoPosition>().Chunks())
        {
            var positions = chunk.Get<DemoPosition>();
            for (var row = 0; row < chunk.Count && worldCount < worldSprites.Length; row++)
            {
                if (chunk.Has<DemoSprite>())
                {
                    // Sprite entities are drawn textured by the second query.
                    continue;
                }

                var position = positions[row];
                worldSprites[worldCount++] = new SpriteInstance(
                    new Vector2(position.X - 8f, position.Y - 8f),
                    new Vector2(16f, 16f),
                    new Vector4(0f, 0f, 1f, 1f),
                    device.WhiteTexture,
                    depth: worldCount,
                    color: new Vector4(0.9f, 0.7f, 0.25f, 1f));
            }
        }

        foreach (var chunk in play.World.Query<DemoPosition, DemoSprite>().Chunks())
        {
            var positions = chunk.Get<DemoPosition>();
            var sprites = chunk.Get<DemoSprite>();
            for (var row = 0; row < chunk.Count && worldCount < worldSprites.Length; row++)
            {
                var position = positions[row];
                var sprite = sprites[row];
                worldSprites[worldCount++] = new SpriteInstance(
                    new Vector2(position.X - (sprite.SizeX / 2f), position.Y - (sprite.SizeY / 2f)),
                    new Vector2(sprite.SizeX, sprite.SizeY),
                    new Vector4(0f, 0f, 1f, 1f),
                    demoTexture,
                    depth: worldCount,
                    color: Vector4.One);
            }
        }
    }
    else
    {
        for (var i = 0; i < document.Count && worldCount < worldSprites.Length; i++)
        {
            if (!document.TryGet<DemoPosition>(document.Entities[i], out var position))
            {
                continue;
            }

            if (document.TryGet<DemoSprite>(document.Entities[i], out var sprite)
                && sprite.TextureAsset == DemoSprite.TextureAssetDefault
                && demoTexture != device.WhiteTexture)
            {
                worldSprites[worldCount++] = new SpriteInstance(
                    new Vector2(position.X - (sprite.SizeX / 2f), position.Y - (sprite.SizeY / 2f)),
                    new Vector2(sprite.SizeX, sprite.SizeY),
                    new Vector4(0f, 0f, 1f, 1f),
                    demoTexture,
                    depth: worldCount,
                    color: Vector4.One);
                continue;
            }

            worldSprites[worldCount++] = new SpriteInstance(
                new Vector2(position.X - 8f, position.Y - 8f),
                new Vector2(16f, 16f),
                new Vector4(0f, 0f, 1f, 1f),
                device.WhiteTexture,
                depth: worldCount,
                color: i == selected ? new Vector4(0.35f, 0.9f, 0.45f, 1f) : new Vector4(0.65f, 0.72f, 0.85f, 1f));
        }
    }

    device.SetRenderTarget(viewportTarget);
    device.BeginFrame(new Vector4(0.08f, 0.09f, 0.13f, 1f));
    var worldCamera = new Camera2D { Position = Vector2.Zero, Zoom = 1f, PixelSnap = false };
    device.DrawSprites(worldSprites.AsSpan(0, worldCount), worldCamera.CreateViewProjection(viewportWidth, viewportHeight));
    device.EndFrame();
    device.SetRenderTarget(null);

    // ---- UI frame.
    ui.Begin(input.Mouse, window.Width, window.Height);

    ui.Rect(leftPanel, PanelColor());
    ui.Rect(rightPanel, PanelColor());

    var clickedAdd = ui.Button("add", new UiRect(leftPanel.X + 10, leftPanel.Y + 10, 68, 28), ButtonColor());
    var clickedDelete = ui.Button("del", new UiRect(leftPanel.X + 84, leftPanel.Y + 10, 68, 28), ButtonColor());
    var clickedRename = ui.Button("ren", new UiRect(leftPanel.X + 158, leftPanel.Y + 10, 68, 28), ButtonColor());
    var clickedUndo = ui.Button("undo", new UiRect(leftPanel.X + 10, leftPanel.Y + 44, 68, 28), ButtonColor());
    var clickedRedo = ui.Button("redo", new UiRect(leftPanel.X + 84, leftPanel.Y + 44, 68, 28), ButtonColor());
    if (play is null)
    {
        if (ui.Button("play", new UiRect(leftPanel.X + 158, leftPanel.Y + 44, 68, 28), PlayColor()))
        {
            play = PlaySession.Start(document);
            playLoop = new GameLoop(play.World);
            status = "PLAYING";
            Console.WriteLine($"play: {play.World.Count} entities loaded from the document snapshot");
        }
    }
    else if (ui.Button("stop", new UiRect(leftPanel.X + 158, leftPanel.Y + 44, 68, 28), StopColor()))
    {
        var steps = playLoop!.Tick;
        play!.Stop();
        play = null;
        playLoop = null;
        status = "stopped";
        Console.WriteLine($"stop: world discarded after {steps} fixed steps; the document is unchanged");
    }

    // ---- Hierarchy: wheel scroll over the panel, culled rows, rename in place.
    var listRect = new UiRect(leftPanel.X + 6, leftPanel.Y + 82, leftPanel.Width - 12, leftPanel.Height - 88);
    if (listRect.Contains(input.Mouse.Position) && input.Mouse.Wheel != 0f)
    {
        hierarchyScroll = System.Math.Clamp(hierarchyScroll - (input.Mouse.Wheel * RowHeight), 0f, System.Math.Max(0f, (document.Count * RowHeight) - listRect.Height));
    }

    var firstRow = System.Math.Max(0, (int)(hierarchyScroll / RowHeight));
    var lastRow = System.Math.Min(document.Count - 1, (int)((hierarchyScroll + listRect.Height) / RowHeight));
    for (var i = firstRow; i <= lastRow; i++)
    {
        var id = document.Entities[i];
        var rowY = listRect.Y + (i * RowHeight) - (int)hierarchyScroll;
        var row = new UiRect(listRect.X, rowY, listRect.Width, RowHeight - 4);
        if (renaming && i == selected)
        {
            var renameResult = ui.TextField("rename", row, ref renameText, ref renameCaret, input.Text, keys, MeasureText, RenameColor());
            if (renameResult.Submitted)
            {
                if (renameText.Length > 0)
                {
                    history.Execute(new RenameEntityCommand(id, renameText));
                    status = "renamed";
                }

                renaming = false;
                ui.ReleaseFocus();
            }
        }
        else if (ui.Button($"entity:{id}", row, i == selected ? SelectedColor() : ButtonColor()))
        {
            selected = i;
            renaming = false;
            inspectorScroll = 0f;
        }
    }

    if (document.Count > 0)
    {
        selected = System.Math.Min(selected, document.Count - 1);
        if (clickedDelete)
        {
            history.Execute(new DeleteEntityCommand(document.Entities[selected]));
            renaming = false;
            status = "deleted";
        }

        if (clickedRename && !renaming)
        {
            renameText = document.GetName(document.Entities[selected]);
            renameCaret = renameText.Length;
            renaming = true;
        }
    }

    if (clickedAdd)
    {
        history.Execute(new AddEntityCommand($"Entity {document.Count + 1}"));
        selected = document.Count - 1;
        renaming = false;
        status = "added";
    }

    if (clickedUndo && history.Undo())
    {
        status = "undo";
    }

    if (clickedRedo && history.Redo())
    {
        status = "redo";
    }

    // ---- Inspector: components of the selected entity; float and int fields edit through text.
    var textCount = 0;
    if (rightPanel.Contains(input.Mouse.Position) && input.Mouse.Wheel != 0f)
    {
        inspectorScroll = System.Math.Clamp(inspectorScroll - (input.Mouse.Wheel * FieldHeight), 0f, System.Math.Max(0f, inspectorExtent - rightPanel.Height));
    }

    var inspectorTop = rightPanel.Y + 10 - (int)inspectorScroll;
    if (document.Count > 0)
    {
        var entityId = document.Entities[selected];
        textCount += WriteLabel(font, textSprites, textCount, document.GetName(entityId), new Vector2(rightPanel.X + 12, inspectorTop), TitleColor());
        inspectorTop += 26;

        foreach (var componentId in document.ComponentIds(entityId).ToArray())
        {
            document.TryGetComponentBytes(entityId, componentId, out var bytes);
            var info = ComponentRegistry.GetInfo(componentId);
            var title = info is null ? $"Unknown #{componentId} ({bytes!.Length} B)" : info.Name[(info.Name.LastIndexOf('.') + 1)..];
            textCount += WriteLabel(font, textSprites, textCount, title, new Vector2(rightPanel.X + 12, inspectorTop), SubtitleColor());
            inspectorTop += 22;

            if (info is null)
            {
                continue;
            }

            var fields = ComponentFields.Describe(componentId, bytes!);
            for (var f = 0; f < fields.Count; f++)
            {
                var field = fields[f];
                var draftKey = $"{componentId}:{f}";
                if (field.Kind == FieldKind.Unsupported)
                {
                    textCount += WriteLabel(font, textSprites, textCount, $"{field.Name}  (read-only)", new Vector2(rightPanel.X + 20, inspectorTop + 5), TextColor());
                    inspectorTop += FieldHeight;
                    continue;
                }

                // While the field is focused the draft follows the user's typing; otherwise it
                // snaps back to the value in the document.
                if (ui.FocusedId != $"field:{componentId}:{f}")
                {
                    fieldDrafts[draftKey] = field.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                var draft = fieldDrafts.TryGetValue(draftKey, out var stored) ? stored : fieldDrafts[draftKey] = field.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var draftCaret = draft.Length;
                var editing = ui.TextField(
                    $"field:{componentId}:{f}",
                    new UiRect(rightPanel.X + 20, inspectorTop, rightPanel.Width - 40, FieldHeight),
                    ref draft,
                    ref draftCaret,
                    input.Text,
                    keys,
                    MeasureText,
                    FieldColor());
                if (editing.Changed || ui.FocusedId == $"field:{componentId}:{f}")
                {
                    fieldDrafts[draftKey] = draft;
                }

                textCount += WriteLabel(font, textSprites, textCount, field.Name, new Vector2(rightPanel.X + 22, inspectorTop + 5), TextColor());

                inspectorTop += FieldHeight + 2;
                if (editing.Submitted && float.TryParse(draft, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                {
                    var edited = ComponentFields.Apply(componentId, bytes!, f, parsed);
                    history.Execute(new SetComponentBytesCommand(entityId, componentId, edited));
                    status = $"{field.Name} = {parsed}";
                }
            }

            inspectorTop += 10;
        }

        // The wheel clamp next frame needs the content height measured this frame.
        inspectorExtent = inspectorTop + (int)inspectorScroll - rightPanel.Y + 10;
    }

    // ---- Viewport widget: the target as one textured quad; clicks pick the nearest entity.
    ui.Rect(new UiRect(viewport.X - 2, viewport.Y - 2, viewport.Width + 4, viewport.Height + 4), PanelColor());
    ui.Rect(viewport, ViewportColor());

    var pickNow = viewport.Contains(input.Mouse.Position)
        && input.Mouse.WasPressed(MouseButton.Left)
        && !ui.IsMouseOverUi;
    if (pickNow)
    {
        var world = ViewportMath.ScreenToWorld(input.Mouse.Position, viewport, Vector2.Zero, 1f);
        var best = -1;
        var bestDistance = (float)(PickRadius * PickRadius);
        for (var i = 0; i < document.Count; i++)
        {
            if (!document.TryGet<DemoPosition>(document.Entities[i], out var position))
            {
                continue;
            }

            var distance = Vector2.DistanceSquared(new Vector2(position.X, position.Y), world);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        if (best >= 0)
        {
            selected = best;
            status = $"picked {document.GetName(document.Entities[best])}";
        }
    }

    var footer = $"entities: {document.Count}   undo: {history.Depth}   {status}" + (play is not null ? "   PLAYING" : string.Empty);
    textCount += WriteLabel(font, textSprites, textCount, footer, new Vector2(viewport.X + 8, viewport.Y + viewport.Height - 24), TextColor());

    var uiWritten = ui.End(uiSprites);
    device.BeginFrame(new Vector4(0.05f, 0.06f, 0.10f, 1f));
    device.DrawSprites(uiSprites.AsSpan(0, uiWritten), ScreenProjection(window.Width, window.Height));

    // The viewport image is one textured quad between the UI panels and the text layer.
    Span<SpriteInstance> viewportQuad = [new SpriteInstance(
        new Vector2(viewport.X, viewport.Y),
        new Vector2(viewport.Width, viewport.Height),
        new Vector4(0f, 0f, 1f, 1f),
        viewportTarget,
        depth: 0,
        color: Vector4.One)];
    device.DrawSprites(viewportQuad, ScreenProjection(window.Width, window.Height));

    device.DrawSprites(textSprites.AsSpan(0, textCount), ScreenProjection(window.Width, window.Height), SpriteDrawMode.SignedDistanceField);
    device.EndFrame();

    framesRendered++;
    if (frameLimit > 0)
    {
        RunSmokeStep();
    }

    if (frameLimit > 0 && framesRendered >= frameLimit)
    {
        break;
    }
}

Console.WriteLine($"Frames: {framesRendered}  entities: {document.Count}  undo depth: {history.Depth}  {status}");
return 0;

// Scripted smoke: exercises rename, inspector edit, play, stop and click-selection without a human.
void RunSmokeStep()
{
    if (framesRendered == 10)
    {
        var id = document.Entities[0];
        history.Execute(new RenameEntityCommand(id, "Player*"));
        status = "smoke rename";
    }

    if (framesRendered == 20)
    {
        // The field edit only runs when the first entity carries the demo position component;
        // foreign scenes (for example the platformer save) are exercised as read-only raw bytes.
        var id = document.Entities[0];
        if (document.TryGetComponentBytes(id, 61, out var bytes))
        {
            var edited = ComponentFields.Apply(61, bytes!, 0, -200f);
            history.Execute(new SetComponentBytesCommand(id, 61, edited));
            status = "smoke field edit";
        }
        else
        {
            status = "smoke field edit skipped (no DemoPosition)";
        }
    }

    if (framesRendered == 30 && play is null)
    {
        play = PlaySession.Start(document);
        playLoop = new GameLoop(play.World);
        status = "PLAYING";
    }

    if (framesRendered == 40)
    {
        // Click-select: project the first entity's world position back into the viewport.
        var position = document.TryGet<DemoPosition>(document.Entities[0], out var p) ? new Vector2(p.X, p.Y) : Vector2.Zero;
        var pointer = ViewportMath.WorldToScreen(position, ViewportRect(), Vector2.Zero, 1f);
        var world = ViewportMath.ScreenToWorld(pointer, ViewportRect(), Vector2.Zero, 1f);
        status = $"smoke pick at {world.X:F0},{world.Y:F0}";
    }

    if (framesRendered == 90 && play is not null)
    {
        play!.Stop();
        play = null;
        playLoop = null;
        status = "stopped";
    }
}

UiRect ViewportRect() => new(264, 12, window.Width - 264 - 260 - 36, window.Height - 24);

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
    document.Add(player, new DemoPosition { X = -120f, Y = -40f });
    document.Add(player, new DemoSpin { Speed = 90f, Phase = 0 });
    document.Add(player, new DemoSprite { SizeX = 32f, SizeY = 32f });
    var coin = document.CreateEntity("Coin");
    document.Add(coin, new DemoPosition { X = 40f, Y = -20f });
    document.Add(coin, new DemoSprite { SizeX = 16f, SizeY = 16f });
    var platform = document.CreateEntity("Platform");
    document.Add(platform, new DemoPosition { X = 160f, Y = 60f });
    return document;
}

static Vector4 PanelColor() => new(0.10f, 0.10f, 0.15f, 0.95f);

static Vector4 ButtonColor() => new(0.22f, 0.24f, 0.33f, 1f);

static Vector4 SelectedColor() => new(0.30f, 0.38f, 0.55f, 1f);

static Vector4 PlayColor() => new(0.25f, 0.55f, 0.30f, 1f);

static Vector4 StopColor() => new(0.75f, 0.30f, 0.25f, 1f);

static Vector4 RenameColor() => new(0.30f, 0.34f, 0.45f, 1f);

static Vector4 FieldColor() => new(0.20f, 0.22f, 0.30f, 1f);

static Vector4 ViewportColor() => new(0.08f, 0.09f, 0.13f, 1f);

static Vector4 TitleColor() => new(1f, 0.95f, 0.85f, 1f);

static Vector4 SubtitleColor() => new(0.55f, 0.75f, 0.95f, 1f);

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

/// <summary>
/// Draws the entity with the demo texture at the given size instead of a debug quad; the asset
/// GUID is shared by every demo sprite and set once after the asset import.
/// </summary>
internal struct DemoSprite
{
    public float SizeX;
    public float SizeY;
    public Guid TextureAsset;

    /// <summary>Asset id of demo.bmp, assigned at startup; the component stores a copy per entity.</summary>
    public static Guid TextureAssetDefault;
}

internal static class DemoComponents
{
    static DemoComponents()
    {
        ComponentRegistry.Register<DemoPosition>(61);
        ComponentRegistry.Register<DemoSpin>(62);
        ComponentRegistry.Register<DemoSprite>(63);
    }

    public static void Ensure() { }
}
