using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Physics;
using OpenEngine.Core.Assets;
using OpenEngine.Core.Particles;
using OpenEngine.Core.Systems;

namespace Platformer;

/// <summary>
/// Writes sprites for body-owning entities into the shared sprite buffer, right after the tilemap
/// quads. The pose is interpolated between the last two physics steps with the frame's alpha.
/// </summary>
internal sealed class SpriteEmitSystem : ISystem
{
    private const float PlayerWidth = 12f;
    private const float PlayerHeight = 14f;

    private readonly IPhysicsWorld _world;
    private readonly Tilemap _map;
    private readonly SpriteInstance[] _sprites;
    private readonly ParticleSystem _particles;

    public SpriteEmitSystem(IPhysicsWorld world, Tilemap map, SpriteInstance[] sprites, ParticleSystem particles)
    {
        _world = world;
        _map = map;
        _sprites = sprites;
        _particles = particles;
    }

    /// <summary>Where the tilemap quads end in the sprite buffer; set every frame before the run.</summary>
    public int Offset { get; set; }

    /// <summary>Interpolation fraction of the frame; set from the previous frame report.</summary>
    public float Alpha { get; set; } = 1f;

    /// <summary>Sprites written by the last run.</summary>
    public int Count { get; private set; }

    public string Name => "sprites.emit";

    public void Update(in FrameContext context)
    {
        var written = Offset;

        foreach (var chunk in context.World.Query<PlayerBody>().Chunks())
        {
            var bodies = chunk.Get<PlayerBody>();
            for (var i = 0; i < chunk.Count && written < _sprites.Length; i++)
            {
                var state = _world.GetState(bodies[i].Body);
                _sprites[written++] = new SpriteInstance(
                    state.InterpolatePosition(Alpha),
                    new Vector2(PlayerWidth, PlayerHeight),
                    _map.Uv(48),
                    _map.Texture,
                    1f);
            }
        }

        written = EmitSensors(context, written);
        written = EmitMovers(context, written);
        written += _particles.Write(_sprites.AsSpan(written), _map.Texture, 0.8f);
        Count = written - Offset;
    }

    private int EmitSensors(in FrameContext context, int written)
    {
        foreach (var chunk in context.World.Query<Sensor>().Chunks())
        {
            var sensors = chunk.Get<Sensor>();
            for (var i = 0; i < chunk.Count && written < _sprites.Length; i++)
            {
                if (sensors[i].Consumed && sensors[i].Kind == SensorKind.Coin)
                {
                    continue;
                }

                var state = _world.GetState(sensors[i].Body);
                _sprites[written++] = new SpriteInstance(
                    state.Position - new Vector2(_map.TileWidth / 2f, _map.TileHeight / 2f),
                    new Vector2(_map.TileWidth, _map.TileHeight),
                    _map.Uv(sensors[i].Tile),
                    _map.Texture,
                    1f);
            }
        }

        return written;
    }

    private int EmitMovers(in FrameContext context, int written)
    {
        foreach (var chunk in context.World.Query<Mover>().Chunks())
        {
            var movers = chunk.Get<Mover>();
            for (var i = 0; i < chunk.Count && written < _sprites.Length; i++)
            {
                var state = _world.GetState(movers[i].Body);
                _sprites[written++] = new SpriteInstance(
                    state.InterpolatePosition(Alpha) - new Vector2(_map.TileWidth * 1.5f, _map.TileHeight / 2f),
                    new Vector2(_map.TileWidth * 3, _map.TileHeight),
                    _map.Uv(movers[i].Tile),
                    _map.Texture,
                    1f);
            }
        }

        return written;
    }
}
