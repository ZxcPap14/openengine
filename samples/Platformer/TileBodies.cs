using System.Numerics;
using OpenEngine.Contracts.Physics;
using OpenEngine.Core.Assets;

namespace Platformer;

/// <summary>
/// Turns solid tiles into static bodies at level build time: neighbouring filled tiles of one row
/// merge into a single box, so a 64×24 level produces tens of bodies instead of a thousand.
/// </summary>
internal static class TileBodies
{
    /// <summary>Tile ids with collision; coins and spikes are separate sensor entities, not tiles.</summary>
    public static bool IsSolid(int tile) => tile is 0 or 1 or 3;

    /// <summary>Creates one static box per horizontal run of solid tiles.</summary>
    /// <returns>Number of bodies created.</returns>
    public static int Build(Tilemap map, IPhysicsWorld world, uint category)
    {
        var created = 0;
        var halfHeight = map.TileHeight / 2f;

        for (var y = 0; y < map.Height; y++)
        {
            var x = 0;
            while (x < map.Width)
            {
                if (!IsSolid(map[x, y]))
                {
                    x++;
                    continue;
                }

                var start = x;
                while (x < map.Width && IsSolid(map[x, y]))
                {
                    x++;
                }

                var tiles = x - start;
                var desc = new BodyDesc
                {
                    Type = BodyType.Static,
                    Shape = ShapeDesc.Box(new Vector2(tiles * map.TileWidth / 2f, halfHeight)),
                    Position = new Vector2((start + (tiles / 2f)) * map.TileWidth, (y + 0.5f) * map.TileHeight),
                    Category = category,
                    // A pair interacts when both masks match, so level geometry accepts every
                    // category the game gives its bodies; filtering happens on the moving side.
                    CollisionMask = uint.MaxValue,
                };

                world.CreateBody(in desc);
                created++;
            }
        }

        return created;
    }
}
