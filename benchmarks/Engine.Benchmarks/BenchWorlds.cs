using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Core.ECS;

namespace OpenEngine.Benchmarks;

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

/// <summary>What the renderer needs to know about an entity.</summary>
internal struct Renderable
{
    public TextureHandle Texture;
    public Vector2 Size;
    public Vector4 Color;
    public float Depth;
}

/// <summary>Builds the same kind of world for every scenario: three components, one texture.</summary>
internal static class BenchWorlds
{
    /// <summary>Component ids match <c>samples/HelloEcs</c>, so scene bytes are comparable.</summary>
    public const int PositionId = 0;
    public const int VelocityId = 1;
    public const int RenderableId = 2;

    /// <summary>Handle used by every sprite; a real device would own it.</summary>
    public static readonly TextureHandle Texture = new(1);

    private static bool _registered;

    /// <summary>Registers the benchmark components once per process.</summary>
    public static void RegisterComponents()
    {
        if (_registered)
        {
            return;
        }

        ComponentRegistry.Register<Position>(PositionId);
        ComponentRegistry.Register<Velocity>(VelocityId);
        ComponentRegistry.Register<Renderable>(RenderableId);
        _registered = true;
    }

    /// <summary>Creates a world with <paramref name="count"/> entities that have all components.</summary>
    /// <param name="count">Entity count.</param>
    /// <returns>The populated world.</returns>
    public static World CreateWorld(int count)
    {
        RegisterComponents();

        var world = new World();
        var random = new Random(1234);
        for (var i = 0; i < count; i++)
        {
            var entity = world.Create();
            world.Add(entity, new Position
            {
                X = (float)((random.NextDouble() * 2 - 1) * 900),
                Y = (float)((random.NextDouble() * 2 - 1) * 900),
            });
            world.Add(entity, new Velocity
            {
                X = (float)(random.NextDouble() * 2 - 1) * 120,
                Y = (float)(random.NextDouble() * 2 - 1) * 120,
            });
            world.Add(entity, new Renderable
            {
                Texture = Texture,
                Size = new Vector2(16f, 16f),
                Color = new Vector4(0.5f + ((float)random.NextDouble() * 0.5f), 0.5f, 1f, 1f),
                Depth = i * 0.0001f,
            });
        }

        return world;
    }
}
