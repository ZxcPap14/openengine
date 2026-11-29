using System.Diagnostics;
using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;
using OpenEngine.Core.Animation;
using OpenEngine.Core.Assets;
using OpenEngine.Core.Input;
using OpenEngine.Core.Rendering;
using OpenEngine.Graphics;
using OpenEngine.Graphics.D3D11;
using OpenEngine.Platform.Windows;

// Args: [frameLimit]
var frameLimit = args.Length > 0 && int.TryParse(args[0], out var f) ? f : 0;

using var window = new Win32Window("Open Engine — Tiles", 1280, 720);
using var device = new D3D11GraphicsDevice(window.Handle, window.Width, window.Height);

const int tileSize = 16;
var atlas = CreateAtlas(device, tileSize);
var map = BuildMap(atlas, tileSize);
var renderer = new TilemapRenderer();
var sprites = new SpriteInstance[4096];
var camera = new Camera2D { Zoom = 2f, PixelSnap = true };

var player = new Player(new Vector2(4 * tileSize, 6 * tileSize));

// The game reads actions, not keys: WASD and the arrows merge into two axes, the stick joins
// them. Remapping is one call, for example inputMap.Rebind("Move").BindAxis(Key.Q, Key.E).
var inputMap = new InputActionMap();
inputMap.Add("Move").BindAxis(Key.A, Key.D).BindAxis(Key.Left, Key.Right).BindStick(StickAxis.LeftStickX);
inputMap.Add("Strafe").BindAxis(Key.W, Key.S).BindAxis(Key.Up, Key.Down).BindStick(StickAxis.LeftStickY);
var actions = new InputActions(inputMap);

var clock = Stopwatch.StartNew();
var lastFrame = clock.Elapsed;
var framesRendered = 0;
var tileTime = TimeSpan.Zero;
var submitTime = TimeSpan.Zero;

Console.WriteLine($"Backend: {(device.IsSoftware ? "WARP" : "hardware")}  map: {map.Width}x{map.Height} tiles");
Console.WriteLine("WASD/arrows: move, Esc: quit");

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
    var delta = (float)(now - lastFrame).TotalSeconds;
    lastFrame = now;

    if (window.Width > 0 && window.Height > 0 && (window.Width != device.Width || window.Height != device.Height))
    {
        device.Resize(window.Width, window.Height);
    }

    player.Update(actions, map, delta);
    FollowCamera(camera, player.Position, map, device.Width, device.Height);

    var tileStart = clock.Elapsed;
    var halfWidth = device.Width / (2f * camera.Zoom);
    var halfHeight = device.Height / (2f * camera.Zoom);
    var viewMin = new Vector2(camera.Position.X - halfWidth, camera.Position.Y - halfHeight);
    var viewMax = new Vector2(camera.Position.X + halfWidth, camera.Position.Y + halfHeight);
    var written = renderer.Build(map, Vector2.Zero, viewMin, viewMax, 0f, sprites);

    written += player.Emit(map, sprites.AsSpan(written), 1f);
    tileTime += clock.Elapsed - tileStart;

    var submitStart = clock.Elapsed;
    device.BeginFrame(new Vector4(0.05f, 0.06f, 0.10f, 1f));
    device.SetSampler(TextureFilter.Point);
    device.DrawSprites(sprites.AsSpan(0, written), camera.CreateViewProjection(device.Width, device.Height));
    submitTime += clock.Elapsed - submitStart;
    device.EndFrame();

    framesRendered++;
    if (frameLimit > 0 && framesRendered >= frameLimit)
    {
        break;
    }
}

var frames = System.Math.Max(1, framesRendered);
Console.WriteLine($"Frames: {framesRendered}  sprites/frame: {device.LastSpriteCount}  draw calls: {device.LastBatchCount}");
Console.WriteLine($"Average visible tiles: {renderer.LastVisibleTiles}  build: {tileTime.TotalMilliseconds / frames:F2} ms, submit: {submitTime.TotalMilliseconds / frames:F2} ms");
return 0;

static void FollowCamera(Camera2D camera, Vector2 target, Tilemap map, int viewportWidth, int viewportHeight)
{
    var halfWidth = viewportWidth / (2f * camera.Zoom);
    var halfHeight = viewportHeight / (2f * camera.Zoom);
    var size = map.PixelSize;

    camera.Position = new Vector2(
        System.Math.Clamp(target.X, halfWidth, System.Math.Max(halfWidth, size.X - halfWidth)),
        System.Math.Clamp(target.Y, halfHeight, System.Math.Max(halfHeight, size.Y - halfHeight)));
}

static Tilemap BuildMap(TextureHandle atlas, int tileSize)
{
    var map = new Tilemap(64, 24, 16, 16, 8, 8, atlas);
    map.Fill(2);

    // Grass on the top two rows, a floor line, and a few platforms.
    for (var x = 0; x < map.Width; x++)
    {
        map[x, 0] = 1;
        map[x, 1] = 1;
    }

    for (var x = 0; x < map.Width; x++)
    {
        map[x, 18] = 0;
        map[x, 19] = 0;
    }

    for (var x = 8; x < 18; x++)
    {
        map[x, 14] = 0;
    }

    for (var x = 26; x < 38; x++)
    {
        map[x, 11] = 0;
    }

    for (var x = 44; x < 52; x++)
    {
        map[x, 15] = 0;
    }

    for (var y = 12; y < 18; y++)
    {
        map[22, y] = 0;
        map[40, y] = 0;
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
            2 => new Vector3(60, 60, 80),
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

/// <summary>Moves on the map plane, plays walk animation and draws one sprite.</summary>
internal sealed class Player
{
    private const float Speed = 220f;

    private readonly SpriteAnimator _animator = new SpriteAnimator()
        .Add(new AnimationClip("idle", [48], 1f))
        .Add(new AnimationClip("walk", [48, 49, 50, 51], 8f));

    public Player(Vector2 start)
    {
        Position = start;
        _animator.Play("idle");
    }

    public Vector2 Position { get; private set; }

    public void Update(InputActions actions, Tilemap map, float delta)
    {
        var direction = new Vector2(actions.Value("Move"), actions.Value("Strafe"));

        var moving = direction != Vector2.Zero;
        if (moving)
        {
            Position += Vector2.Normalize(direction) * Speed * delta;
            Position = Vector2.Clamp(Position, Vector2.Zero, map.PixelSize - new Vector2(map.TileWidth, map.TileHeight));
            _animator.Play("walk");
        }
        else
        {
            _animator.Play("idle");
        }

        _animator.Advance(delta);
    }

    public int Emit(Tilemap map, Span<SpriteInstance> destination, float depth)
    {
        if (destination.Length == 0)
        {
            return 0;
        }

        destination[0] = new SpriteInstance(
            Position,
            new Vector2(map.TileWidth, map.TileHeight),
            map.Uv(_animator.CurrentTile),
            map.Texture,
            depth);

        return 1;
    }
}
