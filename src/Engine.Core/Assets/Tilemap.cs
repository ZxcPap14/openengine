using System.Numerics;
using OpenEngine.Contracts.Graphics;

namespace OpenEngine.Core.Assets;

/// <summary>
/// Tile grid over a texture atlas: one integer per cell, negative means empty.
/// </summary>
/// <remarks>
/// The map is plain data, not a component: a tilemap is an asset shared by entities, and an array
/// cannot live in a component because components are unmanaged. Entities point at a tilemap by
/// handle, and the renderer turns the visible part into sprites.
/// </remarks>
public sealed class Tilemap
{
    /// <summary>Value of an empty cell.</summary>
    public const int Empty = -1;

    private readonly int[] _tiles;

    /// <summary>Creates a tilemap filled with empty cells.</summary>
    /// <param name="width">Map width in tiles.</param>
    /// <param name="height">Map height in tiles.</param>
    /// <param name="tileWidth">Tile width in pixels.</param>
    /// <param name="tileHeight">Tile height in pixels.</param>
    /// <param name="atlasColumns">Number of tile columns in the atlas.</param>
    /// <param name="atlasRows">Number of tile rows in the atlas.</param>
    /// <param name="texture">Atlas sampled by the tile indices.</param>
    public Tilemap(
        int width,
        int height,
        int tileWidth,
        int tileHeight,
        int atlasColumns,
        int atlasRows,
        TextureHandle texture)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tileWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tileHeight);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(atlasColumns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(atlasRows);

        Width = width;
        Height = height;
        TileWidth = tileWidth;
        TileHeight = tileHeight;
        AtlasColumns = atlasColumns;
        AtlasRows = atlasRows;
        Texture = texture;
        _tiles = new int[width * height];
        Array.Fill(_tiles, Empty);
    }

    /// <summary>Map width in tiles.</summary>
    public int Width { get; }

    /// <summary>Map height in tiles.</summary>
    public int Height { get; }

    /// <summary>Tile width in pixels.</summary>
    public int TileWidth { get; }

    /// <summary>Tile height in pixels.</summary>
    public int TileHeight { get; }

    /// <summary>Number of tile columns in the atlas.</summary>
    public int AtlasColumns { get; }

    /// <summary>Number of tile rows in the atlas.</summary>
    public int AtlasRows { get; }

    /// <summary>Atlas sampled by the tile indices.</summary>
    public TextureHandle Texture { get; }

    /// <summary>Map size in pixels.</summary>
    public Vector2 PixelSize => new(Width * TileWidth, Height * TileHeight);

    /// <summary>Gets or sets a cell; negative means empty.</summary>
    /// <param name="x">Column index.</param>
    /// <param name="y">Row index.</param>
    public int this[int x, int y]
    {
        get => _tiles[Index(x, y)];
        set => _tiles[Index(x, y)] = value;
    }

    /// <summary>True when the coordinates are inside the map.</summary>
    public bool Contains(int x, int y) => (uint)x < (uint)Width && (uint)y < (uint)Height;

    /// <summary>Fills every cell with one tile index, or with <see cref="Empty"/>.</summary>
    public void Fill(int tile) => Array.Fill(_tiles, tile);

    /// <summary>Texture rectangle of a tile index.</summary>
    /// <param name="tile">Tile index; the atlas is filled left to right, top to bottom.</param>
    public Vector4 Uv(int tile)
    {
        if (tile < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tile), tile, "Empty tiles have no texture rectangle.");
        }

        var column = tile % AtlasColumns;
        var row = tile / AtlasColumns;
        var u = 1f / AtlasColumns;
        var v = 1f / AtlasRows;
        return new Vector4(column * u, row * v, (column + 1) * u, (row + 1) * v);
    }

    /// <summary>True when the cell holds a tile.</summary>
    public bool IsFilled(int x, int y) => this[x, y] >= 0;

    private int Index(int x, int y)
    {
        if (!Contains(x, y))
        {
            throw new ArgumentOutOfRangeException(nameof(x), x, $"Cell ({x}, {y}) is outside a {Width}x{Height} map.");
        }

        return (y * Width) + x;
    }
}
