using System.Numerics;
using OpenEngine.Contracts.Graphics;
using Xunit;

namespace OpenEngine.Graphics.Tests;

public sealed class SpriteBatcherTests
{
    private static readonly Vector4 FullUv = new(0f, 0f, 1f, 1f);

    [Fact]
    public void Emits_one_quad_and_two_triangles_per_sprite()
    {
        var batcher = new SpriteBatcher();
        var sprites = new[]
        {
            new SpriteInstance(new Vector2(0, 0), new Vector2(10, 10), FullUv, new TextureHandle(0)),
            new SpriteInstance(new Vector2(20, 0), new Vector2(10, 10), FullUv, new TextureHandle(0)),
        };

        var vertices = new SpriteVertex[8];
        var indices = new ushort[12];
        var batches = batcher.Build(sprites, vertices, indices);

        var batch = Assert.Single(batches.ToArray());
        Assert.Equal(12, batch.IndexCount);
        Assert.Equal(new ushort[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 }, indices);
    }

    [Fact]
    public void Builds_quad_at_position_with_origin()
    {
        var batcher = new SpriteBatcher();
        var sprites = new[]
        {
            new SpriteInstance(
                position: new Vector2(100, 50),
                size: new Vector2(20, 10),
                uv: FullUv,
                texture: new TextureHandle(0),
                origin: new Vector2(10, 5)),
        };

        var vertices = new SpriteVertex[4];
        var indices = new ushort[6];
        batcher.Build(sprites, vertices, indices);

        Assert.Equal(new Vector2(90, 45), vertices[0].Position);
        Assert.Equal(new Vector2(110, 45), vertices[1].Position);
        Assert.Equal(new Vector2(110, 55), vertices[2].Position);
        Assert.Equal(new Vector2(90, 55), vertices[3].Position);
    }

    [Fact]
    public void Rotates_quad_around_its_origin()
    {
        var batcher = new SpriteBatcher();
        var sprites = new[]
        {
            new SpriteInstance(
                position: new Vector2(10, 10),
                size: new Vector2(2, 2),
                uv: FullUv,
                texture: new TextureHandle(0),
                rotation: System.MathF.PI / 2f),
        };

        var vertices = new SpriteVertex[4];
        var indices = new ushort[6];
        batcher.Build(sprites, vertices, indices);

        // Quarter turn: (0,0) stays, (2,0) moves to (0,2).
        Assert.Equal(10f, vertices[0].Position.X, 4);
        Assert.Equal(10f, vertices[0].Position.Y, 4);
        Assert.Equal(10f, vertices[1].Position.X, 4);
        Assert.Equal(12f, vertices[1].Position.Y, 4);
    }

    [Fact]
    public void Sorts_by_texture_then_depth_and_splits_batches()
    {
        var batcher = new SpriteBatcher();
        var sprites = new[]
        {
            new SpriteInstance(new Vector2(0, 0), new Vector2(1, 1), FullUv, new TextureHandle(1), depth: 2),
            new SpriteInstance(new Vector2(0, 0), new Vector2(1, 1), FullUv, new TextureHandle(0), depth: 5),
            new SpriteInstance(new Vector2(0, 0), new Vector2(1, 1), FullUv, new TextureHandle(0), depth: 1),
        };

        var vertices = new SpriteVertex[12];
        var indices = new ushort[18];
        var batches = batcher.Build(sprites, vertices, indices).ToArray();

        Assert.Equal(2, batches.Length);
        Assert.Equal(new TextureHandle(0), batches[0].Texture);
        Assert.Equal(12, batches[0].IndexCount);
        Assert.Equal(new TextureHandle(1), batches[1].Texture);
        Assert.Equal(6, batches[1].IndexCount);
    }

    [Fact]
    public void Splits_when_the_vertex_limit_is_reached()
    {
        const int spriteCount = 20_000;
        var sprites = new SpriteInstance[spriteCount];
        for (var i = 0; i < spriteCount; i++)
        {
            sprites[i] = new SpriteInstance(new Vector2(i, 0), new Vector2(1, 1), FullUv, new TextureHandle(0));
        }

        var vertices = new SpriteVertex[spriteCount * 4];
        var indices = new ushort[spriteCount * 6];
        var batches = new SpriteBatcher().Build(sprites, vertices, indices).ToArray();

        Assert.Equal(2, batches.Length);
        Assert.Equal(0, batches[0].FirstVertex);
        Assert.Equal(16_383 * 4, batches[1].FirstVertex);
        Assert.Equal(16_383 * 6, batches[0].IndexCount);
        Assert.Equal(3_617 * 6, batches[1].IndexCount);
        Assert.Equal(spriteCount * 6, batches.Sum(batch => batch.IndexCount));
    }

    [Fact]
    public void Caps_to_the_smallest_provided_buffer()
    {
        var sprites = new[]
        {
            new SpriteInstance(Vector2.Zero, Vector2.One, FullUv, new TextureHandle(0)),
            new SpriteInstance(Vector2.Zero, Vector2.One, FullUv, new TextureHandle(0)),
        };

        var vertices = new SpriteVertex[4];
        var indices = new ushort[12];
        var batches = new SpriteBatcher().Build(sprites, vertices, indices);

        Assert.Equal(6, Assert.Single(batches.ToArray()).IndexCount);
    }
}
