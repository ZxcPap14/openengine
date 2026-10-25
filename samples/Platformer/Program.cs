using System.Diagnostics;
using System.Numerics;
using OpenEngine.Audio;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;
using OpenEngine.Contracts.Physics;
using OpenEngine.Core.Assets;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Input;
using OpenEngine.Core.Particles;
using OpenEngine.Core.Rendering;
using OpenEngine.Core.Scenes;
using OpenEngine.Graphics;
using OpenEngine.Graphics.D3D11;
using OpenEngine.Graphics.Text;
using OpenEngine.Physics.Minimal;
using OpenEngine.Platform.Windows;
using OpenEngine.Runtime.Looping;
using OpenEngine.UI;
using Platformer;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

// Args: [frameLimit]
var frameLimit = args.Length > 0 && int.TryParse(args[0], out var f) ? f : 0;

using var window = new Win32Window("Open Engine — Platformer", 1280, 720);
using var device = new D3D11GraphicsDevice(window.Handle, window.Width, window.Height);

const int tileSize = 16;
var atlas = CreateAtlas(device, tileSize);
var map = BuildMap(atlas, tileSize);
var renderer = new TilemapRenderer();
var sprites = new SpriteInstance[4096];
var uiSprites = new SpriteInstance[256];
var textSprites = new SpriteInstance[1024];
var camera = new Camera2D { Zoom = 2f, PixelSnap = true };

var fontPath = Path.Combine(AppContext.BaseDirectory, "DejaVuSans.ttf");
using var fontStream = File.OpenRead(fontPath);
var font = FontAtlas.Bake(device, fontStream, 20);
var ui = new UiContext(device.WhiteTexture);

// Audio is optional: without an endpoint the game stays silent instead of failing.
Sfx? sfx = null;
if (WasapiAudioDevice.TryCreate(out var audioDevice, out var audioError))
{
    sfx = new Sfx(audioDevice!);
    Console.WriteLine($"audio: {audioDevice!.SampleRate} Hz");
}
else
{
    Console.WriteLine($"audio: no endpoint ({audioError?.GetType().Name})");
}

using var audio = audioDevice;

ComponentRegistry.Register<PlayerBody>(0);
ComponentRegistry.Register<GameState>(1);

// The fixed-step loop is the M2 integration seam: the controller and the gameplay rules run in the
// logic phase, the physics step in the physics phase, sprite emission in the update phase.
var world = new World();
var loop = new GameLoop(world, 1d / 60d);

// The game reads actions, not keys; the jump goes through the action buffer, so a press slightly
// before landing still fires on landing.
var inputMap = new InputActionMap();
inputMap.Add("Move").BindAxis(Key.A, Key.D).BindAxis(Key.Left, Key.Right).BindStick(StickAxis.LeftStickX);
inputMap.Add("Jump").Bind(Key.Space).Bind(Key.W).Bind(Key.Up).Bind(GamepadButton.A);
var actions = new InputActions(inputMap);
var buffer = new ActionBuffer(actions);

// Static level bodies are built once at startup, not per frame: horizontal runs of solid tiles
// merge into single boxes.
var physics = new PhysicsWorld();
TileBodies.Build(map, physics, Layers.Solid);

const float playerHalfWidth = 6f;
const float playerHalfHeight = 7f;
var halfExtents = new Vector2(playerHalfWidth, playerHalfHeight);
var spawn = new Vector2(4.5f * tileSize, 19.5f * tileSize);
BodyHandle body = BodyHandle.Invalid;

var player = world.Create();
world.Add(player, new PlayerBody { Body = BodyHandle.Invalid, HalfExtents = halfExtents });

var game = world.Create();
world.Add(game, new GameState { Score = 0, Health = 3, Checkpoint = spawn, Phase = GamePhase.Playing });

// Sensors: coins to collect, spikes to avoid, the finish line and two checkpoints. Entities are
// created without bodies first; bodies are bound below, because a loaded save comes back without
// bodies and gets exactly the same binding pass as a fresh game.
var sensorEntities = new List<Entity>();

foreach (var (x, y) in new[] { (10, 15), (13, 15), (20, 12), (34, 14), (44, 11), (56, 15), (18, 19), (31, 19), (42, 19) })
{
    sensorEntities.Add(CreateSensor(world, new Vector2((x + 0.5f) * tileSize, (y + 0.5f) * tileSize), SensorKind.Coin, 5, new Vector2(5f, 5f)));
}

foreach (var (x, y) in new[] { (24, 19), (36, 19), (47, 19) })
{
    sensorEntities.Add(CreateSensor(world, new Vector2((x + 0.5f) * tileSize, (y + 0.5f) * tileSize), SensorKind.Hazard, 4, new Vector2(7f, 5f)));
}

sensorEntities.Add(CreateSensor(world, new Vector2(59.5f * tileSize, 19.5f * tileSize), SensorKind.Finish, 6, new Vector2(8f, 15f)));
sensorEntities.Add(CreateSensor(world, new Vector2(30.5f * tileSize, 19.5f * tileSize), SensorKind.Checkpoint, 7, new Vector2(8f, 15f)));
sensorEntities.Add(CreateSensor(world, new Vector2(45.5f * tileSize, 19.5f * tileSize), SensorKind.Checkpoint, 7, new Vector2(8f, 15f)));

// A kinematic platform oscillating over the second pit: a timing challenge, one body.
var mover = world.Create();
world.Add(mover, new Mover
{
    Body = BodyHandle.Invalid,
    Origin = new Vector2(51.5f * tileSize, 19f * tileSize),
    Amplitude = 26f,
    Rate = 1.2f,
    Phase = 0f,
    Tile = 3,
});

// The checkpoint save survives a restart: entities come back with their state, then the binding
// pass below gives every component a fresh body in the fresh world.
var sceneStore = new SceneStore();
var savePath = Path.Combine(AppContext.BaseDirectory, "platformer-save.scene");
if (File.Exists(savePath))
{
    using (var stream = File.OpenRead(savePath))
    {
        sceneStore.Load(stream, world);
    }

    game = SingleWith<GameState>(world);
    player = SingleWith<PlayerBody>(world);
    mover = SingleWith<Mover>(world);
    sensorEntities.Clear();
    foreach (var chunk in world.Query<Sensor>().Chunks())
    {
        for (var i = 0; i < chunk.Count; i++)
        {
            sensorEntities.Add(chunk.Entities[i]);
        }
    }

    Console.WriteLine($"save loaded: score {world.Get<GameState>(game).Score}, {sensorEntities.Count} sensors left");
}

// Binding: one pass over everything that holds a body handle, fresh game or loaded save alike.
var sensors = new Dictionary<BodyHandle, Entity>();
foreach (var entity in sensorEntities)
{
    var component = world.Get<Sensor>(entity);
    var category = component.Kind switch
    {
        SensorKind.Coin => Layers.Pickup,
        SensorKind.Hazard => Layers.Hazard,
        _ => Layers.Trigger,
    };
    var sensorBody = physics.CreateBody(new BodyDesc
    {
        Type = BodyType.Static,
        Shape = ShapeDesc.Box(component.HalfExtents),
        Position = component.Center,
        IsSensor = true,
        Category = category,
        CollisionMask = Layers.Player,
    });
    component.Body = sensorBody;
    world.Set(entity, component);
    sensors.Add(sensorBody, entity);
}

var playerComponent = world.Get<PlayerBody>(player);
var start = world.Get<GameState>(game).Checkpoint;
body = physics.CreateBody(new BodyDesc
{
    Type = BodyType.Dynamic,
    Shape = ShapeDesc.Box(playerComponent.HalfExtents),
    Position = start,
    Friction = 0f,
    Category = Layers.Player,
    CollisionMask = Layers.Solid | Layers.Platform | Layers.Pickup | Layers.Hazard | Layers.Trigger,
});
playerComponent.Body = body;
world.Set(player, playerComponent);

var moverComponent = world.Get<Mover>(mover);
var moverBody = physics.CreateBody(new BodyDesc
{
    Type = BodyType.Kinematic,
    Shape = ShapeDesc.Box(new Vector2(24f, 8f)),
    Position = moverComponent.Origin,
    Category = Layers.Platform,
    CollisionMask = Layers.Solid | Layers.Player,
});
moverComponent.Body = moverBody;
world.Set(mover, moverComponent);

var particles = new ParticleSystem(512);
var controller = new PlayerControllerSystem(physics, actions, buffer, Layers.Solid | Layers.Platform, particles, sfx);
var gameplay = new GameplaySystem(physics, game, player, sensors, (map.Height + 2) * tileSize, particles, sfx);
var emit = new SpriteEmitSystem(physics, map, sprites, particles);
loop.Logic.Add(controller);
loop.Logic.Add(gameplay, ["player.controller"]);
loop.Physics.Add(new PhysicsStepSystem(physics));
loop.Update.Add(emit);

var clock = Stopwatch.StartNew();
var lastFrame = clock.Elapsed;
var framesRendered = 0;
var alpha = 1f;
var runTime = TimeSpan.Zero;

Console.WriteLine($"Backend: {(device.IsSoftware ? "WARP" : "hardware")}  map: {map.Width}x{map.Height} tiles  bodies: {physics.BodyCount}  fixed step: 1/60 s");
Console.WriteLine("A/D or arrows: move, Space/W/Up or gamepad A: jump, Esc: quit");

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

    var playerState = physics.GetState(body);
    FollowCamera(camera, playerState.InterpolatePosition(alpha), map, device.Width, device.Height);

    var halfWidth = device.Width / (2f * camera.Zoom);
    var halfHeight = device.Height / (2f * camera.Zoom);
    var viewMin = new Vector2(camera.Position.X - halfWidth, camera.Position.Y - halfHeight);
    var viewMax = new Vector2(camera.Position.X + halfWidth, camera.Position.Y + halfHeight);

    emit.Offset = renderer.Build(map, Vector2.Zero, viewMin, viewMax, 0f, sprites);
    var report = loop.RunFrame(frameDelta, now.TotalSeconds);
    alpha = (float)report.Alpha;

    ref var gameState = ref world.Get<GameState>(game);
    if (gameState.Phase == GamePhase.Playing)
    {
        runTime += TimeSpan.FromSeconds(frameDelta);
    }

    // HUD and screens are immediate-mode UI in screen space; the world keeps its own camera.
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
    textCount += WriteLabel(font, textSprites, textCount, $"Счёт: {gameState.Score}", new Vector2(12, 34), new Vector4(1f, 0.95f, 0.85f, 1f));
    textCount += WriteLabel(font, textSprites, textCount, $"Время: {runTime.TotalSeconds:F1} с", new Vector2(12, 58), new Vector4(0.8f, 0.85f, 0.95f, 1f));

    if (screenPanel is { } screen)
    {
        var died = gameState.Phase == GamePhase.Died;
        var title = died ? "Вы погибли" : "Победа!";
        var titleColor = died ? new Vector4(0.95f, 0.4f, 0.35f, 1f) : new Vector4(0.45f, 0.9f, 0.55f, 1f);
        var subtitle = died
            ? "Нажми «Заново», чтобы попробовать ещё раз"
            : $"Счёт: {gameState.Score}   Время: {runTime.TotalSeconds:F1} с";
        textCount += WriteCentered(font, textSprites, textCount, title, screen.X + (screen.Width / 2), screen.Y + 26, titleColor);
        textCount += WriteCentered(font, textSprites, textCount, subtitle, screen.X + (screen.Width / 2), screen.Y + 58, new Vector4(0.9f, 0.93f, 1f, 1f));
        textCount += WriteCentered(font, textSprites, textCount, "Заново", screen.X + (screen.Width / 2), screen.Y + 104, new Vector4(0.15f, 0.08f, 0.02f, 1f));
    }

    var uiWritten = ui.End(uiSprites);

    device.BeginFrame(new Vector4(0.05f, 0.06f, 0.10f, 1f));
    device.DrawSprites(sprites.AsSpan(0, emit.Offset + emit.Count), camera.CreateViewProjection(device.Width, device.Height));
    device.DrawSprites(uiSprites.AsSpan(0, uiWritten), ScreenProjection(window.Width, window.Height));
    device.DrawSprites(textSprites.AsSpan(0, textCount), ScreenProjection(window.Width, window.Height), SpriteDrawMode.SignedDistanceField);
    device.EndFrame();

    if (gameState.SaveRequested)
    {
        gameState.SaveRequested = false;
        using var saveStream = File.Create(savePath);
        sceneStore.Save(world, saveStream);
    }

    if (restart)
    {
        // A soft restart: health and the clock reset, collected coins stay collected.
        gameState.Health = 3;
        gameState.Phase = GamePhase.Playing;
        physics.SetState(body, new BodyState(gameState.Checkpoint, 0f, Vector2.Zero, 0f, gameState.Checkpoint, 0f));
        runTime = TimeSpan.Zero;
    }

    framesRendered++;
    if (frameLimit > 0 && framesRendered >= frameLimit)
    {
        break;
    }
}

Console.WriteLine($"Frames: {framesRendered}  sprites/frame: {device.LastSpriteCount}  fixed steps: {loop.Tick}  dropped: {loop.DroppedSteps}");
return 0;

static Matrix4x4 ScreenProjection(int width, int height) => new Camera2D
{
    Position = new Vector2(width / 2f, height / 2f),
    Zoom = 1f,
    PixelSnap = false,
}.CreateViewProjection(width, height);

static Entity CreateSensor(World world, Vector2 center, SensorKind kind, int tile, Vector2 halfExtents)
{
    var entity = world.Create();
    world.Add(entity, new Sensor
    {
        Body = BodyHandle.Invalid,
        Kind = kind,
        Tile = tile,
        Center = center,
        HalfExtents = halfExtents,
    });
    return entity;
}

static Entity SingleWith<T>(World world)
    where T : unmanaged
{
    foreach (var chunk in world.Query<T>().Chunks())
    {
        if (chunk.Count > 0)
        {
            return chunk.Entities[0];
        }
    }

    throw new InvalidOperationException($"No entity with {typeof(T).Name} was found.");
}

static void FollowCamera(Camera2D camera, Vector2 target, Tilemap map, int viewportWidth, int viewportHeight)
{
    var halfWidth = viewportWidth / (2f * camera.Zoom);
    var halfHeight = viewportHeight / (2f * camera.Zoom);
    var size = map.PixelSize;

    camera.Position = new Vector2(
        System.Math.Clamp(target.X, halfWidth, System.Math.Max(halfWidth, size.X - halfWidth)),
        System.Math.Clamp(target.Y, halfHeight, System.Math.Max(halfHeight, size.Y - halfHeight)));
}

// Ground with two pits to cross, floating platforms, side walls. Tile ids match the atlas:
// 0 dirt, 1 grass, 3 brick platform; coins, spikes and the finish are entities, not tiles.
static Tilemap BuildMap(TextureHandle atlas, int tileSize)
{
    var map = new Tilemap(64, 24, tileSize, tileSize, 8, 8, atlas);
    map.Fill(Tilemap.Empty);

    for (var y = 0; y < map.Height; y++)
    {
        map[0, y] = 0;
        map[1, y] = 0;
        map[62, y] = 0;
        map[63, y] = 0;
    }

    for (var x = 0; x < map.Width; x++)
    {
        map[x, 20] = 1;
        for (var y = 21; y < map.Height; y++)
        {
            map[x, y] = 0;
        }
    }

    foreach (var (from, to) in new[] { (26, 29), (50, 52) })
    {
        for (var x = from; x <= to; x++)
        {
            for (var y = 20; y < map.Height; y++)
            {
                map[x, y] = Tilemap.Empty;
            }
        }
    }

    foreach (var (from, to, row) in new[] { (8, 14, 16), (18, 22, 13), (32, 38, 15), (42, 46, 12), (54, 58, 16) })
    {
        for (var x = from; x <= to; x++)
        {
            map[x, row] = 3;
        }
    }

    return map;
}

static TextureHandle CreateAtlas(D3D11GraphicsDevice device, int tileSize)
{
    const int columns = 8;
    const int rows = 8;
    var pixels = new byte[columns * tileSize * rows * tileSize * 4];
    var width = columns * tileSize;

    for (var tile = 0; tile < columns * rows; tile++)
    {
        var color = tile switch
        {
            0 => new Vector3(120, 90, 60),
            1 => new Vector3(70, 150, 70),
            3 => new Vector3(150, 110, 85),
            4 => new Vector3(200, 70, 70),
            5 => new Vector3(240, 210, 80),
            6 => new Vector3(90, 220, 120),
            48 => new Vector3(240, 200, 90),
            49 => new Vector3(230, 170, 80),
            50 => new Vector3(220, 140, 70),
            51 => new Vector3(210, 110, 60),
            _ => new Vector3(40, 40, 50),
        };

        var tileX = (tile % columns) * tileSize;
        var tileY = (tile / columns) * tileSize;

        for (var y = 0; y < tileSize; y++)
        {
            for (var x = 0; x < tileSize; x++)
            {
                var index = (((tileY + y) * width) + tileX + x) * 4;
                var border = x == 0 || y == 0 || x == tileSize - 1 || y == tileSize - 1;
                var shade = border ? 0.75f : 1f;

                pixels[index] = (byte)(color.X * shade);
                pixels[index + 1] = (byte)(color.Y * shade);
                pixels[index + 2] = (byte)(color.Z * shade);
                pixels[index + 3] = 255;
            }
        }
    }

    return device.CreateTexture(width, rows * tileSize, pixels);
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
