using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Core.Animation;
using OpenEngine.Core.Assets;
using Xunit;

namespace OpenEngine.Core.Tests;

[Collection(EcsTestSuite.Name)]
public sealed class TilemapTests
{
    private static Tilemap Map(int width = 4, int height = 3) =>
        new(width, height, 16, 16, 8, 8, new TextureHandle(1));

    [Fact]
    public void NewMapIsEmpty()
    {
        var map = Map();

        Assert.Equal(Tilemap.Empty, map[0, 0]);
        Assert.False(map.IsFilled(2, 1));
        Assert.Equal(new Vector2(4 * 16, 3 * 16), map.PixelSize);
    }

    [Fact]
    public void CellsCanBeWrittenAndRead()
    {
        var map = Map();
        map[2, 1] = 7;

        Assert.Equal(7, map[2, 1]);
        Assert.True(map.IsFilled(2, 1));
        Assert.False(map.IsFilled(2, 2));
    }

    [Fact]
    public void OutOfBoundsAccessThrows()
    {
        var map = Map();

        Assert.Throws<ArgumentOutOfRangeException>(() => map[4, 0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => map[-1, 0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => map[0, 3]);
        Assert.False(map.Contains(9, 9));
    }

    [Fact]
    public void FillSetsEveryCell()
    {
        var map = Map();
        map.Fill(3);

        for (var y = 0; y < map.Height; y++)
        {
            for (var x = 0; x < map.Width; x++)
            {
                Assert.Equal(3, map[x, y]);
            }
        }

        map.Fill(Tilemap.Empty);
        Assert.False(map.IsFilled(0, 0));
    }

    [Fact]
    public void UvFollowsAtlasGrid()
    {
        var map = Map();

        Assert.Equal(new Vector4(0f, 0f, 0.125f, 0.125f), map.Uv(0));
        Assert.Equal(new Vector4(0.875f, 0f, 1f, 0.125f), map.Uv(7));
        Assert.Equal(new Vector4(0f, 0.125f, 0.125f, 0.25f), map.Uv(8));
    }

    [Fact]
    public void EmptyTileHasNoUv()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Map().Uv(-1));
    }
}

[Collection(EcsTestSuite.Name)]
public sealed class AnimationTests
{
    private static AnimationClip Clip(int frames = 4, float fps = 8f, bool loop = true) =>
        new("walk", [.. Enumerable.Range(10, frames)], fps, loop);

    [Fact]
    public void FirstFrameBeforeAnyTimePasses()
    {
        var animator = new SpriteAnimator().Add(Clip());
        animator.Play("walk");

        Assert.Equal(10, animator.CurrentTile);
        Assert.True(animator.IsPlaying);
    }

    [Fact]
    public void FramesAdvanceAtClipSpeed()
    {
        var animator = new SpriteAnimator().Add(Clip(fps: 10f));
        animator.Play("walk");

        animator.Advance(0.05f);
        Assert.Equal(10, animator.CurrentTile);

        animator.Advance(0.06f);
        Assert.Equal(11, animator.CurrentTile);

        animator.Advance(0.1f);
        Assert.Equal(12, animator.CurrentTile);
    }

    [Fact]
    public void LoopingClipWrapsAround()
    {
        var animator = new SpriteAnimator().Add(Clip(frames: 4, fps: 10f));
        animator.Play("walk");

        animator.Advance(0.45f);

        Assert.Equal(10, animator.CurrentTile);
        Assert.True(animator.IsPlaying);
        Assert.Equal(0.45f, animator.Time, precision: 6);
    }

    [Fact]
    public void NonLoopingClipStopsOnLastFrame()
    {
        var animator = new SpriteAnimator().Add(Clip(frames: 3, fps: 10f, loop: false));
        animator.Play("walk");

        animator.Advance(1f);

        Assert.Equal(12, animator.CurrentTile);
        Assert.False(animator.IsPlaying);

        animator.Advance(1f);
        Assert.Equal(12, animator.CurrentTile);
    }

    [Fact]
    public void PlayingAnotherClipRestartsTime()
    {
        var animator = new SpriteAnimator()
            .Add(Clip(frames: 4, fps: 10f))
            .Add(new AnimationClip("idle", [20], 1f));
        animator.Play("walk");
        animator.Advance(0.25f);

        animator.Play("idle");

        Assert.Equal(20, animator.CurrentTile);
        Assert.Equal("idle", animator.CurrentClip);
        Assert.Equal(0f, animator.Time);
    }

    [Fact]
    public void ReplayingCurrentClipKeepsTimeUnlessRestartIsAsked()
    {
        var animator = new SpriteAnimator().Add(Clip(fps: 10f));
        animator.Play("walk");
        animator.Advance(0.2f);

        animator.Play("walk");
        Assert.Equal(0.2f, animator.Time, precision: 6);

        animator.Play("walk", restart: true);
        Assert.Equal(0f, animator.Time, precision: 6);
    }

    [Fact]
    public void UnknownClipThrowsWithRegisteredNames()
    {
        var animator = new SpriteAnimator().Add(Clip());

        var error = Assert.Throws<InvalidOperationException>(() => animator.Play("run"));
        Assert.Contains("walk", error.Message);
    }

    [Fact]
    public void DuplicateClipNameThrows()
    {
        var animator = new SpriteAnimator().Add(Clip());

        Assert.Throws<InvalidOperationException>(() => animator.Add(Clip()));
    }

    [Fact]
    public void StoppedAnimatorIgnoresTime()
    {
        var animator = new SpriteAnimator().Add(Clip(fps: 10f));
        animator.Play("walk");
        animator.Stop();

        animator.Advance(0.5f);

        Assert.Equal(10, animator.CurrentTile);
        Assert.False(animator.IsPlaying);
    }

    [Fact]
    public void NegativeDeltaThrows()
    {
        var animator = new SpriteAnimator().Add(Clip());
        animator.Play("walk");

        Assert.Throws<ArgumentOutOfRangeException>(() => animator.Advance(-0.1f));
    }
}
