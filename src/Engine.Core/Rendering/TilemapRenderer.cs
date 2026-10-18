using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Core.Assets;

namespace OpenEngine.Core.Rendering;

/// <summary>
/// Turns the visible part of a <see cref="Tilemap"/> into sprites.
/// </summary>
/// <remarks>
/// <para>
/// Tiles outside the visible world rectangle are never emitted, so a large map costs what is on
/// screen, not what exists in the file. The renderer only writes data: it does not upload, sort or
/// draw, which keeps it testable without a device and usable from any graphics backend.
/// </para>
/// <para>
/// The rectangle is passed explicitly instead of a camera, because the core must not depend on a
/// specific camera type; converting a camera to its visible rectangle is a line of game code.
/// </para>
/// </remarks>
public sealed class TilemapRenderer
{
    /// <summary>Tint applied to every tile.</summary>
    public Vector4 Color { get; set; } = Vector4.One;

    /// <summary>Safety limit for one frame; exceeding it returns zero instead of a partial map.</summary>
    public int MaxTilesPerFrame { get; set; } = 40_000;

    /// <summary>Number of filled tiles the last <see cref="Build"/> considered visible.</summary>
    public int LastVisibleTiles { get; private set; }

    /// <summary>
    /// Writes the visible tiles into <paramref name="destination"/>.
    /// </summary>
    /// <param name="map">Map to draw.</param>
    /// <param name="origin">World position of the map's top-left corner.</param>
    /// <param name="viewMin">Top-left corner of the visible world rectangle.</param>
    /// <param name="viewMax">Bottom-right corner of the visible world rectangle.</param>
    /// <param name="depth">Sort depth for every tile.</param>
    /// <param name="destination">Destination buffer.</param>
    /// <returns>Tiles written, or zero when the buffer cannot hold the visible tiles.</returns>
    public int Build(
        Tilemap map,
        Vector2 origin,
        Vector2 viewMin,
        Vector2 viewMax,
        float depth,
        Span<SpriteInstance> destination)
    {
        ArgumentNullException.ThrowIfNull(map);

        var firstColumn = System.Math.Max(0, (int)System.MathF.Floor((viewMin.X - origin.X) / map.TileWidth));
        var lastColumn = System.Math.Min(map.Width - 1, (int)System.MathF.Floor((viewMax.X - origin.X) / map.TileWidth));
        var firstRow = System.Math.Max(0, (int)System.MathF.Floor((viewMin.Y - origin.Y) / map.TileHeight));
        var lastRow = System.Math.Min(map.Height - 1, (int)System.MathF.Floor((viewMax.Y - origin.Y) / map.TileHeight));

        LastVisibleTiles = 0;
        if (firstColumn > lastColumn || firstRow > lastRow)
        {
            return 0;
        }

        var needed = 0;
        for (var y = firstRow; y <= lastRow; y++)
        {
            for (var x = firstColumn; x <= lastColumn; x++)
            {
                if (map.IsFilled(x, y))
                {
                    needed++;
                }
            }
        }

        LastVisibleTiles = needed;
        if (needed == 0)
        {
            return 0;
        }

        if (needed > destination.Length || needed > MaxTilesPerFrame)
        {
            return 0;
        }

        var size = new Vector2(map.TileWidth, map.TileHeight);
        var written = 0;
        for (var y = firstRow; y <= lastRow; y++)
        {
            for (var x = firstColumn; x <= lastColumn; x++)
            {
                var tile = map[x, y];
                if (tile < 0)
                {
                    continue;
                }

                destination[written++] = new SpriteInstance(
                    origin + new Vector2(x * map.TileWidth, y * map.TileHeight),
                    size,
                    map.Uv(tile),
                    map.Texture,
                    depth,
                    color: Color);
            }
        }

        return written;
    }
}
