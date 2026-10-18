using System.Numerics;
using OpenEngine.Contracts.Graphics;
using Xunit;

namespace OpenEngine.Graphics.Tests;

public sealed class DebugGridTests
{
    private static Camera2D Camera(float zoom = 1f) => new()
    {
        Position = Vector2.Zero,
        Zoom = zoom,
        PixelSnap = false,
    };

    [Theory]
    [InlineData(100, 100, 50f, 6)]
    [InlineData(100, 100, 25f, 10)]
    [InlineData(200, 100, 100f, 4)]
    public void EmitsOneSpritePerVisibleLine(int width, int height, float cell, int expected)
    {
        var grid = new DebugGrid { CellSize = cell };
        var buffer = new SpriteInstance[64];

        var count = grid.Build(Camera(), width, height, new TextureHandle(1), 0f, buffer);

        Assert.Equal(expected, count);
    }

    [Fact]
    public void LineWidthIsOnePixelAtCurrentZoom()
    {
        var grid = new DebugGrid { CellSize = 50f };
        var buffer = new SpriteInstance[64];

        var count = grid.Build(Camera(zoom: 2f), 100, 100, new TextureHandle(1), 0f, buffer);

        for (var i = 0; i < count; i++)
        {
            var size = buffer[i].Size;
            Assert.True(
                System.MathF.Abs(size.X - 0.5f) < 1e-4f || System.MathF.Abs(size.Y - 0.5f) < 1e-4f,
                $"Line {i} is neither vertical nor horizontal: {size}.");
        }
    }

    [Fact]
    public void LinesStayInsideVisibleWorld()
    {
        var grid = new DebugGrid { CellSize = 20f };
        var buffer = new SpriteInstance[256];
        var camera = new Camera2D { Position = new Vector2(7f, -13f), Zoom = 1f, PixelSnap = false };

        var count = grid.Build(camera, 100, 80, new TextureHandle(1), 0f, buffer);

        // Left edge of the visible world is 7 - 50 = -43, so the first line sits at -40.
        Assert.Contains(buffer[..count].ToArray(), sprite => System.MathF.Abs(sprite.Position.X + 40f) < 1e-3f);
        Assert.All(buffer[..count].ToArray(), sprite =>
            Assert.True(sprite.Position.X >= -43f - 1e-3f && sprite.Position.X <= 57f + 1e-3f));
    }

    [Fact]
    public void CellGrowsUntilGridFitsTheLimit()
    {
        var grid = new DebugGrid { CellSize = 5f, MaxLines = 4 };
        var buffer = new SpriteInstance[64];

        var count = grid.Build(Camera(), 100, 100, new TextureHandle(1), 0f, buffer);

        Assert.True(count <= 4);
        Assert.True(count > 0);
    }

    [Fact]
    public void ReturnsZeroWhenDestinationCannotHoldTheGrid()
    {
        var grid = new DebugGrid { CellSize = 10f };
        var buffer = new SpriteInstance[2];

        var count = grid.Build(Camera(), 100, 100, new TextureHandle(1), 0f, buffer);

        Assert.Equal(0, count);
    }
}
