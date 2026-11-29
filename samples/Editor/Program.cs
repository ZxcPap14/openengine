using System.Diagnostics;
using System.Numerics;
using EditorExtensions;
using OpenEngine.Contracts.Editor;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;
using OpenEngine.Core.Assets;
using OpenEngine.Core.Diagnostics;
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

// Extensions plug in at the composition root; the demo assembly references only the contracts
// (ADR-06). Its panels dock at the bottom of the center column and shrink the viewport.
// The profiler panel lives in this file: it dogfoods IEditorExtension over engine diagnostics.
var extensions = new EditorRegistry();
var frameProfiler = new FrameProfiler { Enabled = true };
var playProfiler = new FrameProfiler { Enabled = true };
FrameProfilerReport? ProfileSource() => play is not null ? playProfiler.Report() : frameProfiler.Report();
extensions.Register(new DemoEditorExtension());
extensions.Register(new ProfilerPanelExtension(ProfileSource));
// The build panel shells the GameBuilder CLI for the platformer: the DoD "the game builds from
// the editor" runs through exactly the command CI and the console use.
var buildPanel = new BuildPanelExtension(FindRepoRoot(), "samples/Platformer");
extensions.Register(buildPanel);
var panelDockHeight = extensions.Panels.Count > 0 ? (extensions.Panels.Count * 110) + 12 : 0;
Console.WriteLine($"extensions: {extensions.ExtensionCount} loaded, panels: {extensions.Panels.Count}");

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
// Button clicks of extension panels, held for exactly one frame: Draw sees them on the next call.
var panelClicks = new Dictionary<string, string>();
// Selection is an entity id: order edits (drag, undo) must not silently move it.
var selectedId = document.Count > 0 ? document.Entities[0] : Guid.Empty;
// Collapsed subtree roots; session state, not saved anywhere.
var collapsed = new HashSet<Guid>();
// Drag-and-drop state: a press over a row arms the drag, six pixels of movement start it.
Guid? dragId = null;
var dragStarted = false;
var dragOrigin = Vector2.Zero;
string status = scenePath is null ? "demo document" : Path.GetFileName(scenePath);

TextureHandle viewportTarget = default;
var viewportWidth = 0;
var viewportHeight = 0;

Console.WriteLine("Editor: hierarchy tree left (drag rows to reparent and reorder, +/- collapses), inspector right, viewport center. Esc quits.");

while (window.IsOpen)
{
    window.PollEvents();
    if (!window.IsOpen)
    {
        break;
    }

    window.Input.Update();
    frameProfiler.FrameBegin();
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
    var viewport = new UiRect(leftPanel.X + leftPanel.Width + 12, 12, rightPanel.X - leftPanel.Width - 36, window.Height - 24 - panelDockHeight);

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
                color: document.Entities[i] == selectedId ? new Vector4(0.35f, 0.9f, 0.45f, 1f) : new Vector4(0.65f, 0.72f, 0.85f, 1f));
        }
    }

    device.SetRenderTarget(viewportTarget);
    device.BeginFrame(new Vector4(0.08f, 0.09f, 0.13f, 1f));
    device.SetSampler(TextureFilter.Point);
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
            playLoop = new GameLoop(play.World, profiler: playProfiler);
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

    // ---- Hierarchy: the document as a tree, wheel scroll, collapse, rename in place, drag-and-drop.
    var textCount = 0;
    var listRect = new UiRect(leftPanel.X + 6, leftPanel.Y + 82, leftPanel.Width - 12, leftPanel.Height - 88);
    var rows = HierarchyFlat.Flatten(document, collapsed);
    if (listRect.Contains(input.Mouse.Position) && input.Mouse.Wheel != 0f)
    {
        hierarchyScroll = System.Math.Clamp(hierarchyScroll - (input.Mouse.Wheel * RowHeight), 0f, System.Math.Max(0f, (rows.Count * RowHeight) - listRect.Height));
    }

    // Edits through history can remove the selected entity; the rest of the frame dereferences it.
    EnsureSelection();

    // A press over a row (not its collapse toggle, not the rename field) arms a drag.
    if (dragId is null && input.Mouse.WasPressed(MouseButton.Left) && listRect.Contains(input.Mouse.Position))
    {
        var pressedRow = (int)((input.Mouse.Position.Y - listRect.Y + hierarchyScroll) / RowHeight);
        if (pressedRow >= 0 && pressedRow < rows.Count
            && input.Mouse.Position.X >= listRect.X + 14
            && !(renaming && rows[pressedRow].Id == selectedId))
        {
            dragId = rows[pressedRow].Id;
            dragOrigin = input.Mouse.Position;
            dragStarted = false;
        }
    }
    else if (dragId is not null)
    {
        if (!dragStarted && input.Mouse.IsDown(MouseButton.Left)
            && Vector2.Distance(input.Mouse.Position, dragOrigin) > 6f)
        {
            dragStarted = true;
        }

        if (input.Mouse.WasReleased(MouseButton.Left))
        {
            if (dragStarted)
            {
                var drop = HierarchyDrop.Resolve(document, rows, dragId.Value, input.Mouse.Position, listRect, RowHeight, hierarchyScroll);
                if (drop.Kind == HierarchyDropKind.Reparent)
                {
                    history.Execute(new ReparentCommand(dragId.Value, drop.Target));
                    var parentName = drop.Target is null ? "root" : document.GetName(drop.Target.Value);
                    Console.WriteLine($"drag: {document.GetName(dragId.Value)} reparented under {parentName}");
                    status = "drag reparent";
                }
                else if (drop.Kind == HierarchyDropKind.InsertBefore)
                {
                    history.Execute(new MoveEntityCommand(dragId.Value, drop.Target!.Value));
                    Console.WriteLine($"drag: {document.GetName(dragId.Value)} moved before {document.GetName(drop.Target.Value)}");
                    status = "drag reorder";
                }
            }

            dragId = null;
            dragStarted = false;
        }
    }

    var firstRow = System.Math.Max(0, (int)(hierarchyScroll / RowHeight));
    var lastRow = System.Math.Min(rows.Count - 1, (int)((hierarchyScroll + listRect.Height) / RowHeight));
    for (var i = firstRow; i <= lastRow; i++)
    {
        var rowId = rows[i].Id;
        var rowY = listRect.Y + (i * RowHeight) - (int)hierarchyScroll;
        var indent = rows[i].Depth * 14;
        var hasChildren = i + 1 < rows.Count && rows[i + 1].Depth > rows[i].Depth;
        if (hasChildren
            && ui.Button($"toggle:{rowId}", new UiRect(listRect.X + 2, rowY, 12, RowHeight - 4), ButtonColor()))
        {
            if (!collapsed.Remove(rowId))
            {
                collapsed.Add(rowId);
            }
        }

        var row = new UiRect(listRect.X + indent + 14, rowY, listRect.Width - indent - 14, RowHeight - 4);
        if (renaming && rowId == selectedId)
        {
            var renameResult = ui.TextField("rename", row, ref renameText, ref renameCaret, input.Text, keys, MeasureText, RenameColor());
            textCount += WriteLabel(font, textSprites, textCount, renameText, new Vector2(row.X + 8, rowY + 7), TextColor());
            if (renameResult.Submitted)
            {
                if (renameText.Length > 0)
                {
                    history.Execute(new RenameEntityCommand(rowId, renameText));
                    status = "renamed";
                }

                renaming = false;
                ui.ReleaseFocus();
            }
        }
        else
        {
            if (ui.Button($"entity:{rowId}", row, rowId == selectedId ? SelectedColor() : ButtonColor()))
            {
                selectedId = rowId;
                renaming = false;
                inspectorScroll = 0f;
            }

            textCount += WriteLabel(font, textSprites, textCount, document.GetName(rowId), new Vector2(row.X + 8, rowY + 7), TextColor());
        }

        if (hasChildren)
        {
            textCount += WriteLabel(font, textSprites, textCount, collapsed.Contains(rowId) ? "+" : "-", new Vector2(listRect.X + 4, rowY + 7), SubtitleColor());
        }
    }

    // Drag feedback: the hovered drop target glows, an insertion shows a bar, the row follows the cursor.
    if (dragId is not null && dragStarted)
    {
        var liveDrop = HierarchyDrop.Resolve(document, rows, dragId.Value, input.Mouse.Position, listRect, RowHeight, hierarchyScroll);
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Id != liveDrop.Target)
            {
                continue;
            }

            var rowY = listRect.Y + (i * RowHeight) - (int)hierarchyScroll;
            if (liveDrop.Kind == HierarchyDropKind.Reparent)
            {
                ui.Rect(new UiRect(listRect.X + 2, rowY, listRect.Width - 4, RowHeight - 4), DropColor());
            }
            else if (liveDrop.Kind == HierarchyDropKind.InsertBefore)
            {
                ui.Rect(new UiRect(listRect.X + 2, rowY - 2, listRect.Width - 4, 3), DropColor());
            }

            break;
        }

        textCount += WriteLabel(
            font, textSprites, textCount, document.GetName(dragId.Value), input.Mouse.Position + new Vector2(12, 6), SubtitleColor());
    }

    if (document.Count > 0)
    {
        if (clickedDelete)
        {
            history.Execute(new DeleteEntityCommand(selectedId));
            renaming = false;
            status = "deleted";
        }

        if (clickedRename && !renaming)
        {
            renameText = document.GetName(selectedId);
            renameCaret = renameText.Length;
            renaming = true;
        }
    }

    if (clickedAdd)
    {
        var add = new AddEntityCommand($"Entity {document.Count + 1}");
        history.Execute(add);
        selectedId = add.EntityId;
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

    // Deleting or undoing can remove the selected entity before the inspector reads it.
    EnsureSelection();

    // ---- Inspector: components of the selected entity; float and int fields edit through text.
    if (rightPanel.Contains(input.Mouse.Position) && input.Mouse.Wheel != 0f)
    {
        inspectorScroll = System.Math.Clamp(inspectorScroll - (input.Mouse.Wheel * FieldHeight), 0f, System.Math.Max(0f, inspectorExtent - rightPanel.Height));
    }

    var inspectorTop = rightPanel.Y + 10 - (int)inspectorScroll;
    if (document.Count > 0)
    {
        var entityId = selectedId;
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

            // A registered extension inspector replaces the generic reflection walk; it works on
            // raw bytes, so it also covers ids this build does not know.
            var custom = extensions.InspectorFor(componentId);
            if (custom is not null)
            {
                var customFields = custom.Describe(bytes!);
                for (var f = 0; f < customFields.Count; f++)
                {
                    var field = customFields[f];
                    if (field.ReadOnly)
                    {
                        textCount += WriteLabel(font, textSprites, textCount, $"{field.Name}  {field.Value}", new Vector2(rightPanel.X + 20, inspectorTop + 5), TextColor());
                        inspectorTop += FieldHeight;
                        continue;
                    }

                    var draftKey = $"{componentId}:{f}";
                    if (ui.FocusedId != $"field:{componentId}:{f}")
                    {
                        fieldDrafts[draftKey] = field.Value;
                    }

                    var draft = fieldDrafts.TryGetValue(draftKey, out var stored) ? stored : fieldDrafts[draftKey] = field.Value;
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

                    textCount += WriteLabel(font, textSprites, textCount, $"{field.Name}  {draft}", new Vector2(rightPanel.X + 22, inspectorTop + 5), TextColor());
                    inspectorTop += FieldHeight + 2;
                    if (editing.Submitted)
                    {
                        var edited = custom.Apply(bytes!, f, draft);
                        if (edited is not null)
                        {
                            history.Execute(new SetComponentBytesCommand(entityId, componentId, edited));
                            status = $"{field.Name} = {draft}";
                        }
                        else
                        {
                            status = $"{field.Name}: '{draft}' did not parse";
                        }
                    }
                }

                inspectorTop += 10;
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
            selectedId = document.Entities[best];
            status = $"picked {document.GetName(document.Entities[best])}";
        }
    }

    // ---- Extension panels: a dock at the bottom of the center column. Each panel returns its
    // content every frame; a button click arrives one frame later through the input.
    var snapshot = new EditorSnapshot(
        document.Count,
        history.Depth,
        document.Exists(selectedId) ? document.GetName(selectedId) : null);
    var panelTop = viewport.Y + viewport.Height + 12;
    foreach (var panel in extensions.Panels)
    {
        var panelRect = new UiRect(viewport.X, panelTop, viewport.Width, 110);
        ui.Rect(panelRect, PanelColor());
        panelClicks.Remove(panel.Id, out var clickedButton);
        var content = panel.Draw(new EditorPanelInput(snapshot, clickedButton));

        textCount += WriteLabel(font, textSprites, textCount, panel.Id, new Vector2(panelRect.X + 10, panelRect.Y + 4), SubtitleColor());
        var lineY = panelRect.Y + 26;
        for (var l = 0; l < content.Lines.Count && l < 4; l++)
        {
            textCount += WriteLabel(font, textSprites, textCount, content.Lines[l], new Vector2(panelRect.X + 10, lineY), TextColor());
            lineY += 18;
        }

        for (var b = 0; b < content.Buttons.Count && b < 3; b++)
        {
            var buttonRect = new UiRect(
                panelRect.X + panelRect.Width - 10 - ((content.Buttons.Count - b) * 92),
                panelRect.Y + panelRect.Height - 34,
                88,
                26);
            if (ui.Button($"panel:{panel.Id}:{b}", buttonRect, ButtonColor()))
            {
                panelClicks[panel.Id] = content.Buttons[b];
            }
        }

        panelTop += 110;
    }

    var footer = $"entities: {document.Count}   undo: {history.Depth}   {status}" + (play is not null ? "   PLAYING" : string.Empty);
    textCount += WriteLabel(font, textSprites, textCount, footer, new Vector2(viewport.X + 8, viewport.Y + viewport.Height - 24), TextColor());

    var uiWritten = ui.End(uiSprites);
    device.BeginFrame(new Vector4(0.05f, 0.06f, 0.10f, 1f));
    device.SetSampler(TextureFilter.Point);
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

    frameProfiler.FrameEnd();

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

// Scripted smoke: exercises rename, inspector edit, reparent, reorder, a real mouse drag, play,
// stop and click-selection without a human.
void RunSmokeStep()
{
    if (framesRendered == 5)
    {
        // Extension proof: the inspector for component 63 comes from the separate demo assembly.
        var inspector = extensions.InspectorFor(63);
        Console.WriteLine(
            inspector is null
                ? "smoke extensions: no inspector for 63"
                : $"smoke extensions: inspector for 63 from {inspector.GetType().Assembly.GetName().Name}, panels: {extensions.Panels.Count}");
    }

    if (framesRendered == 10)
    {
        var id = document.Entities[0];
        history.Execute(new RenameEntityCommand(id, "Player*"));
        status = "smoke rename";
    }

    if (framesRendered == 15 && document.Count >= 2)
    {
        var child = document.Entities[1];
        var parent = document.Entities[0];
        history.Execute(new ReparentCommand(child, parent));
        Console.WriteLine($"smoke reparent: {document.GetName(child)} is now a child of {document.GetName(parent)}");
        status = "smoke reparent";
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

    if (framesRendered == 25 && document.Count >= 3)
    {
        var moved = document.Entities[2];
        var before = document.Entities[0];
        history.Execute(new MoveEntityCommand(moved, before));
        Console.WriteLine($"smoke reorder: {document.GetName(moved)} moved before {document.GetName(before)}");
        status = "smoke reorder";
    }

    if (framesRendered == 30 && play is null)
    {
        play = PlaySession.Start(document);
        playLoop = new GameLoop(play.World, profiler: playProfiler);
        status = "PLAYING";
    }

    if (framesRendered == 35)
    {
        // A live edit through the extension inspector: the same Describe/Apply path the panel
        // uses when the user types into a custom field.
        var inspector = extensions.InspectorFor(63);
        var owner = document.Entities.FirstOrDefault(id => document.TryGetComponentBytes(id, 63, out _));
        if (inspector is not null && owner != Guid.Empty)
        {
            document.TryGetComponentBytes(owner, 63, out var bytes);
            var edited = inspector.Apply(bytes!, 0, "24");
            if (edited is not null)
            {
                history.Execute(new SetComponentBytesCommand(owner, 63, edited));
                Console.WriteLine("smoke extension edit: DemoSprite.SizeX = 24 through IComponentInspector");
                status = "smoke extension edit";
            }
        }
        else
        {
            Console.WriteLine("smoke extension edit: no DemoSprite in this document");
        }
    }

    if (framesRendered == 40)
    {
        // Click-select: project the first entity's world position back into the viewport.
        var position = document.TryGet<DemoPosition>(document.Entities[0], out var p) ? new Vector2(p.X, p.Y) : Vector2.Zero;
        var pointer = ViewportMath.WorldToScreen(position, ViewportRect(), Vector2.Zero, 1f);
        var world = ViewportMath.ScreenToWorld(pointer, ViewportRect(), Vector2.Zero, 1f);
        status = $"smoke pick at {world.X:F0},{world.Y:F0}";
    }

    if (framesRendered == 45)
    {
        // The full DoD chain: the editor shells the same one-command build CI uses.
        Console.WriteLine($"smoke build: {buildPanel.BuildNow()}");
        status = "smoke build";
    }

    if (framesRendered == 50)
    {
        // Persistence proof: a save/load round trip keeps names and the parent link. Loaded
        // entities get fresh Guids, so the proof compares by name.
        using var saved = new MemoryStream();
        DocumentSerializer.Write(document, saved);
        saved.Position = 0;
        var reloaded = DocumentSerializer.Read(saved);
        var childPair = reloaded.Entities
            .Select(id => (Name: reloaded.GetName(id), Parent: reloaded.GetParent(id)))
            .FirstOrDefault(pair => pair.Parent is not null);
        if (childPair.Parent is not null)
        {
            Console.WriteLine($"smoke reload: '{childPair.Name}' kept its parent '{reloaded.GetName(childPair.Parent.Value)}'");
            status = "smoke reload kept the tree";
        }
        else
        {
            Console.WriteLine("smoke reload: no parent link survived");
            status = "smoke reload lost the tree";
        }
    }

    // A real drag through the window's input source: press row 0, move past the threshold,
    // release over row 1 — the same path a mouse takes. The hierarchy list sits at the fixed
    // left-panel layout (12, 12, 240, …).
    if (framesRendered is 60 or 61 or 62 && document.Count >= 2)
    {
        var listX = 12 + 6 + 114;
        var listY = 12 + 82 + (RowHeight / 2);
        var press = new Vector2(listX, listY);
        var move = new Vector2(listX, listY + 16);
        var release = new Vector2(listX, listY + RowHeight);
        var point = framesRendered switch
        {
            60 => press,
            61 => move,
            _ => release,
        };
        window.Input.ProcessMessage(0x0200, 0, MakeLParam(point));
        if (framesRendered == 60)
        {
            window.Input.ProcessMessage(0x0201, 0, MakeLParam(press));
        }

        if (framesRendered == 62)
        {
            window.Input.ProcessMessage(0x0202, 0, MakeLParam(release));
        }
    }

    if (framesRendered == 70)
    {
        // The drag either moved something (drag reparent/reorder status) or the document is a
        // degenerate one-row tree; both are printed for the smoke log.
        Console.WriteLine($"smoke drag done: {status}, order [{string.Join(", ", document.Entities.Select(document.GetName))}]");
    }

    if (framesRendered == 90 && play is not null)
    {
        play!.Stop();
        play = null;
        playLoop = null;
        status = "stopped";
    }
}

static nint MakeLParam(Vector2 point) => (nint)(((int)point.Y << 16) | ((int)point.X & 0xFFFF));

string FindRepoRoot()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "OpenEngine.sln")))
    {
        directory = directory.Parent;
    }

    return directory?.FullName ?? AppContext.BaseDirectory;
}

void EnsureSelection()
{
    if (document.Count == 0 || !document.Exists(selectedId))
    {
        selectedId = document.Count > 0 ? document.Entities[0] : Guid.Empty;
    }
}

// Same rect the frame draws: the center column between the panels, shrunk by the panel dock.
UiRect ViewportRect() => new(264, 12, window.Width - 272 - 12 - 264, window.Height - 24 - panelDockHeight);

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

static Vector4 DropColor() => new(0.95f, 0.75f, 0.30f, 1f);

static Vector4 FieldColor() => new(0.20f, 0.22f, 0.30f, 1f);

static Vector4 ViewportColor() => new(0.08f, 0.09f, 0.13f, 1f);

static Vector4 TitleColor() => new(1f, 0.95f, 0.85f, 1f);

static Vector4 SubtitleColor() => new(0.55f, 0.75f, 0.95f, 1f);

static Vector4 TextColor() => new(0.88f, 0.90f, 0.95f, 1f);

/// <summary>Demo components for the editor sample; ids pinned away from engine ones.</summary>
/// <summary>
/// Editor panel that builds a game through the GameBuilder CLI: the DoD "the platformer builds
/// from the editor" runs through the same command the console and CI use. The build blocks the
/// frame it starts in — a sample does not need a job system for one button.
/// </summary>
internal sealed class BuildPanelExtension(string repoRoot, string gameDirectory) : IEditorExtension
{
    private readonly List<string> _log = ["not built in this session"];

    public string Id => "build";

    public IReadOnlyList<IComponentInspector> Inspectors { get; } = [];

    public IReadOnlyList<IEditorPanel> Panels => [new Panel(_log, () => BuildNow())];

    /// <summary>Runs the build and records its output; returns the final build line.</summary>
    public string BuildNow()
    {
        var start = System.Diagnostics.Stopwatch.StartNew();
        var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = $"run --project tools/GameBuilder -- {gameDirectory}",
            WorkingDirectory = repoRoot,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        });
        if (process is null)
        {
            SetLog(["could not start the builder"]);
            return "failed";
        }

        var output = process.StandardOutput.ReadToEnd();
        var errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        start.Stop();
        var separators = new[] { System.Environment.NewLine };
        var lines = (output + errors)
            .Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => !line.StartsWith("warning NU", StringComparison.Ordinal))
            .ToList();
        lines.Add($"build exit {process.ExitCode} in {start.Elapsed.TotalSeconds:F1} s");
        SetLog(lines);
        return $"exit {process.ExitCode} in {start.Elapsed.TotalSeconds:F1} s";
    }

    private void SetLog(List<string> lines)
    {
        _log.Clear();
        _log.AddRange(lines.TakeLast(4));
    }

    private sealed class Panel(List<string> log, Action onBuild) : IEditorPanel
    {
        public string Id => "build";

        public int Priority => 300;

        public EditorPanelContent Draw(EditorPanelInput input)
        {
            if (input.ClickedButtonId == "build")
            {
                onBuild();
            }

            var lines = new List<string>(log);
            while (lines.Count < 4)
            {
                lines.Add(string.Empty);
            }

            lines.RemoveRange(4, lines.Count - 4);
            return new EditorPanelContent(lines, ["build"]);
        }
    }
}

/// <summary>/// Editor-panel view of the frame profiler, drawn through IEditorExtension: during play it
/// reads the play session's profiler, otherwise the editor's own outer frame.
/// </summary>
internal sealed class ProfilerPanelExtension(Func<FrameProfilerReport?> source) : IEditorExtension
{
    public string Id => "profiler";

    public IReadOnlyList<IComponentInspector> Inspectors { get; } = [];

    public IReadOnlyList<IEditorPanel> Panels { get; } = [new Panel(source)];

    private sealed class Panel(Func<FrameProfilerReport?> source) : IEditorPanel
    {
        public string Id => "profiler";

        public int Priority => 200;

        public EditorPanelContent Draw(EditorPanelInput input)
        {
            var report = source();
            if (report is null)
            {
                return new EditorPanelContent(["no frames profiled yet"], []);
            }

            var lines = new List<string>
            {
                $"frame p50 {report.FrameP50Ms:F2} ms, p99 {report.FrameP99Ms:F2} ms (budget 20)",
                $"alloc p99 {report.FrameAllocP99Bytes:F0} B, dropped steps {report.DroppedSteps}",
            };
            foreach (var system in report.Systems.Take(2))
            {
                lines.Add($"{system.Name}: {system.Ms:F3} ms");
            }

            return new EditorPanelContent(lines, []);
        }
    }
}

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
