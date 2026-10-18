using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Core.Assets;
using OpenEngine.Core.Rendering;
using Xunit;

namespace OpenEngine.Core.Tests;

[Collection(EcsTestSuite.Name)]
public sealed class TilemapRendererTests
{
    private static Tilemap Map(int width = 10, int height = 10)
    {
        var map = new Tilemap(width, height, 16, 16, 8, 8, new TextureHandle(3));
        map.Fill(1);
        return map;
    }

    [Fact]
    public void EmitsOneSpritePerFilledVisibleTile()
    {
        var renderer = new TilemapRenderer();
        var destination = new SpriteInstance[256];

        var count = renderer.Build(Map(), Vector2.Zero, new Vector2(0, 0), new Vector2(31, 31), 0f, destination);

        Assert.Equal(4, count);
        Assert.Equal(4, renderer.LastVisibleTiles);
    }

    [Fact]
    public void TilesOutsideTheViewAreNotEmitted()
    {
        var renderer = new TilemapRenderer();
        var destination = new SpriteInstance[256];

        // View covers the second tile column only.
        var count = renderer.Build(Map(), Vector2.Zero, new Vector2(16, 0), new Vector2(31, 15), 0f, destination);

        Assert.Equal(1, count);
        Assert.Equal(new Vector2(16, 0), destination[0].Position);
    }

    [Fact]
    public void EmptyTilesAreSkipped()
    {
        var map = Map();
        map[0, 0] = Tilemap.Empty;
        map[1, 1] = Tilemap.Empty;
        var renderer = new TilemapRenderer();
        var destination = new SpriteInstance[256];

        var count = renderer.Build(map, Vector2.Zero, new Vector2(0, 0), new Vector2(31, 31), 0f, destination);

        Assert.Equal(2, count);
    }

    [Fact]
    public void ViewLargerThanTheMapIsClipped()
    {
        var renderer = new TilemapRenderer();
        var destination = new SpriteInstance[1024];

        var count = renderer.Build(Map(), Vector2.Zero, new Vector2(-1000, -1000), new Vector2(1000, 1000), 0f, destination);

        Assert.Equal(100, count);
    }

    [Fact]
    public void ViewOutsideTheMapEmitsNothing()
    {
        var renderer = new TilemapRenderer();
        var destination = new SpriteInstance[16];

        var count = renderer.Build(Map(), Vector2.Zero, new Vector2(500, 500), new Vector2(600, 600), 0f, destination);

        Assert.Equal(0, count);
        Assert.Equal(0, renderer.LastVisibleTiles);
    }

    [Fact]
    public void MapOriginOffsetsTiles()
    {
        var renderer = new TilemapRenderer();
        var destination = new SpriteInstance[16];

        var count = renderer.Build(Map(), new Vector2(100, 200), new Vector2(100, 200), new Vector2(115, 215), 0f, destination);

        Assert.Equal(1, count);
        Assert.Equal(new Vector2(100, 200), destination[0].Position);
    }

    [Fact]
    public void DestinationTooSmallEmitsNothing()
    {
        var renderer = new TilemapRenderer();
        var destination = new SpriteInstance[2];

        var count = renderer.Build(Map(), Vector2.Zero, new Vector2(0, 0), new Vector2(63, 63), 0f, destination);

        Assert.Equal(0, count);
        Assert.Equal(16, renderer.LastVisibleTiles);
    }

    [Fact]
    public void TileLimitStopsPartialOutput()
    {
        var renderer = new TilemapRenderer { MaxTilesPerFrame = 4 };
        var destination = new SpriteInstance[256];

        var count = renderer.Build(Map(), Vector2.Zero, new Vector2(0, 0), new Vector2(63, 63), 0f, destination);

        Assert.Equal(0, count);
    }

    [Fact]
    public void SpritesCarryTheMapTextureAndUv()
    {
        var map = Map();
        map[0, 0] = 9;
        var renderer = new TilemapRenderer();
        var destination = new SpriteInstance[4];

        renderer.Build(map, Vector2.Zero, Vector2.Zero, new Vector2(15, 15), 2f, destination);

        Assert.Equal(new TextureHandle(3), destination[0].Texture);
        Assert.Equal(map.Uv(9), destination[0].Uv);
        Assert.Equal(2f, destination[0].Depth);
        Assert.Equal(new Vector2(16, 16), destination[0].Size);
    }
}
