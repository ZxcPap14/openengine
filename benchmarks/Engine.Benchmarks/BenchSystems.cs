using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Systems;

namespace OpenEngine.Benchmarks;

/// <summary>The gameplay system every scenario uses: integrate velocity and bounce off the arena.</summary>
internal static class BenchSystems
{
    /// <summary>Arena half-size in units.</summary>
    public const float HalfSize = 900f;

    /// <summary>Moves every entity that has a position and a velocity.</summary>
    /// <param name="world">World to update.</param>
    /// <param name="delta">Step length in seconds.</param>
    public static void Move(World world, float delta)
    {
        foreach (var chunk in world.Query<Position, Velocity>().Chunks())
        {
            var positions = chunk.Get<Position>();
            var velocities = chunk.Get<Velocity>();
            for (var i = 0; i < chunk.Count; i++)
            {
                var position = positions[i];
                var velocity = velocities[i];

                position.X += velocity.X * delta;
                position.Y += velocity.Y * delta;

                if (position.X < -HalfSize || position.X > HalfSize)
                {
                    velocity.X = -velocity.X;
                    position.X = System.Math.Clamp(position.X, -HalfSize, HalfSize);
                }

                if (position.Y < -HalfSize || position.Y > HalfSize)
                {
                    velocity.Y = -velocity.Y;
                    position.Y = System.Math.Clamp(position.Y, -HalfSize, HalfSize);
                }

                positions[i] = position;
                velocities[i] = velocity;
            }
        }
    }

    /// <summary>Copies renderable entities into the sprite array the batcher consumes.</summary>
    /// <param name="world">Source world.</param>
    /// <param name="sprites">Destination; must fit every matching entity.</param>
    /// <returns>Number of sprites written.</returns>
    public static int Extract(World world, Span<SpriteInstance> sprites)
    {
        var written = 0;
        foreach (var chunk in world.Query<Position, Renderable>().Chunks())
        {
            var positions = chunk.Get<Position>();
            var visuals = chunk.Get<Renderable>();
            for (var i = 0; i < chunk.Count; i++)
            {
                var visual = visuals[i];
                sprites[written++] = new SpriteInstance(
                    new Vector2(positions[i].X, positions[i].Y),
                    visual.Size,
                    new Vector4(0f, 0f, 1f, 1f),
                    visual.Texture,
                    visual.Depth,
                    color: visual.Color);
            }
        }

        return written;
    }
}

/// <summary>The move system as the frame loop runs it.</summary>
internal sealed class MoveSystem : ISystem
{
    /// <inheritdoc />
    public string Name => "move";

    /// <inheritdoc />
    public void Update(in FrameContext context) => BenchSystems.Move(context.World, context.Delta);
}
