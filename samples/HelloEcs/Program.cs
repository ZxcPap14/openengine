using System.Diagnostics;
using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Systems;
using OpenEngine.Graphics;
using OpenEngine.Graphics.D3D11;
using OpenEngine.Platform.Windows;
using OpenEngine.Runtime.Looping;

// Args: [entityCount] [frameLimit]
var entityCount = args.Length > 0 && int.TryParse(args[0], out var s) ? s : 10_000;
var frameLimit = args.Length > 1 && int.TryParse(args[1], out var f) ? f : 0;

using var window = new Win32Window("Open Engine — ECS", 1280, 720);
using var device = new D3D11GraphicsDevice(window.Handle, window.Width, window.Height);

var texture = CreateCheckerboard(device, 64, 64, 8);
var world = new World();
var sprites = new SpriteInstance[entityCount];
var random = new Random(1234);
var camera = new Camera2D { Position = Vector2.Zero, Zoom = 0.75f, PixelSnap = false };

RegisterComponents();
Spawn(world, texture, entityCount, random);

var loop = new GameLoop(world, 1d / 60d);
loop.Logic.Add(new MoveSystem(-900f, 900f));
var clock = Stopwatch.StartNew();
var submitted = 0;
var framesRendered = 0;
var updateTime = TimeSpan.Zero;
var submitTime = TimeSpan.Zero;
var lastFrame = clock.Elapsed;

Console.WriteLine($"Backend: {(device.IsSoftware ? "WARP" : "hardware")}  entities: {world.Count}");
Console.WriteLine("WASD/arrows: move, wheel: zoom, Esc: quit");

while (window.IsOpen)
{
    window.PollEvents();
    if (!window.IsOpen)
    {
        break;
    }

    window.Input.Update();
    var now = clock.Elapsed;
    var delta = (float)(now - lastFrame).TotalSeconds;
    lastFrame = now;

    if (window.Width > 0 && window.Height > 0 && (window.Width != device.Width || window.Height != device.Height))
    {
        device.Resize(window.Width, window.Height);
    }

    MoveCamera(window.Input, camera, delta);

    var updateStart = clock.Elapsed;
    loop.RunFrame(delta, now.TotalSeconds);
    var rendered = Extract(world, sprites);
    updateTime += clock.Elapsed - updateStart;

    var submitStart = clock.Elapsed;
    device.BeginFrame(new Vector4(0.05f, 0.06f, 0.10f, 1f));
    device.SetSampler(TextureFilter.Point);
    device.DrawSprites(sprites.AsSpan(0, rendered), camera.CreateViewProjection(device.Width, device.Height));
    submitTime += clock.Elapsed - submitStart;
    device.EndFrame();
    submitted = rendered;
    framesRendered++;

    if (frameLimit > 0 && framesRendered >= frameLimit)
    {
        break;
    }
}

Console.WriteLine($"Entities: {world.Count}  submitted: {submitted}  draw calls: {device.LastBatchCount}");
var frames = System.Math.Max(1, framesRendered);
Console.WriteLine($"Average update: {updateTime.TotalMilliseconds / frames:F2} ms, submit: {submitTime.TotalMilliseconds / frames:F2} ms");
return 0;

static void RegisterComponents()
{
    ComponentRegistry.Register<Position>(0);
    ComponentRegistry.Register<Velocity>(1);
    ComponentRegistry.Register<Sprite>(2);
}

static void Spawn(World world, TextureHandle texture, int count, Random random)
{
    var half = 900f;
    for (var i = 0; i < count; i++)
    {
        var entity = world.Create();
        var position = new Position
        {
            X = (float)((random.NextDouble() * 2 - 1) * half),
            Y = (float)((random.NextDouble() * 2 - 1) * half),
        };
        var velocity = new Velocity
        {
            X = (float)(random.NextDouble() * 2 - 1) * 120f,
            Y = (float)(random.NextDouble() * 2 - 1) * 120f,
        };

        world.Add(entity, position);
        world.Add(entity, velocity);
        world.Add(entity, new Sprite
        {
            Texture = texture,
            Size = new Vector2(16f, 16f),
            Color = new Vector4(
                (float)random.NextDouble() * 0.5f + 0.5f,
                (float)random.NextDouble() * 0.5f + 0.5f,
                1f,
                1f),
            Depth = i * 0.0001f,
        });
    }
}

static int Extract(World world, SpriteInstance[] sprites)
{
    var written = 0;
    foreach (var chunk in world.Query<Position, Sprite>().Chunks())
    {
        var positions = chunk.Get<Position>();
        var visuals = chunk.Get<Sprite>();
        for (var i = 0; i < chunk.Count; i++)
        {
            sprites[written++] = new SpriteInstance(
                new Vector2(positions[i].X, positions[i].Y),
                visuals[i].Size,
                new Vector4(0f, 0f, 1f, 1f),
                visuals[i].Texture,
                visuals[i].Depth,
                color: visuals[i].Color);
        }
    }

    return written;
}

static void MoveCamera(IInputSource input, Camera2D camera, float delta)
{
    var direction = Vector2.Zero;
    if (input.IsDown(Key.A) || input.IsDown(Key.Left))
    {
        direction.X -= 1f;
    }

    if (input.IsDown(Key.D) || input.IsDown(Key.Right))
    {
        direction.X += 1f;
    }

    if (input.IsDown(Key.W) || input.IsDown(Key.Up))
    {
        direction.Y -= 1f;
    }

    if (input.IsDown(Key.S) || input.IsDown(Key.Down))
    {
        direction.Y += 1f;
    }

    if (direction != Vector2.Zero)
    {
        camera.Position += Vector2.Normalize(direction) * (600f / camera.Zoom) * delta;
    }

    if (input.Mouse.Wheel != 0f)
    {
        camera.Zoom = System.Math.Clamp(camera.Zoom * System.MathF.Pow(1.1f, input.Mouse.Wheel), 0.1f, 4f);
    }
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

            pixels[index] = (byte)(light ? 240 : 60);
            pixels[index + 1] = (byte)(light ? 200 : 90);
            pixels[index + 2] = (byte)(light ? 120 : 160);
            pixels[index + 3] = 255;
        }
    }

    return device.CreateTexture(width, height, pixels);
}

/// <summary>World position in units.</summary>
internal struct Position
{
    public float X;
    public float Y;
}

/// <summary>Velocity in units per second.</summary>
internal struct Velocity
{
    public float X;
    public float Y;
}

/// <summary>How the entity is drawn.</summary>
internal struct Sprite
{
    public TextureHandle Texture;
    public Vector2 Size;
    public Vector4 Color;
    public float Depth;
}

/// <summary>Moves entities and bounces them off the arena walls.</summary>
internal sealed class MoveSystem : ISystem
{
    private readonly float _min;
    private readonly float _max;

    public MoveSystem(float min, float max)
    {
        _min = min;
        _max = max;
    }

    public string Name => "move";

    public void Update(in FrameContext context)
    {
        var delta = context.Delta;
        foreach (var chunk in context.World.Query<Position, Velocity>().Chunks())
        {
            var positions = chunk.Get<Position>();
            var velocities = chunk.Get<Velocity>();
            for (var i = 0; i < chunk.Count; i++)
            {
                var position = positions[i];
                var velocity = velocities[i];

                position.X += velocity.X * delta;
                position.Y += velocity.Y * delta;

                if (position.X < _min || position.X > _max)
                {
                    velocity.X = -velocity.X;
                    position.X = System.Math.Clamp(position.X, _min, _max);
                }

                if (position.Y < _min || position.Y > _max)
                {
                    velocity.Y = -velocity.Y;
                    position.Y = System.Math.Clamp(position.Y, _min, _max);
                }

                positions[i] = position;
                velocities[i] = velocity;
            }
        }
    }
}
