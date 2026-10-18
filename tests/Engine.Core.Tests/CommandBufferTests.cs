using OpenEngine.Core.ECS;
using Xunit;

namespace OpenEngine.Core.Tests;

[Collection(EcsTestSuite.Name)]
public sealed class CommandBufferTests
{
    public CommandBufferTests() => EcsTestComponents.Ensure();

    [Fact]
    public void EmptyBufferDoesNothing()
    {
        var world = new World();
        var commands = new CommandBuffer(world);

        Assert.True(commands.IsEmpty);
        commands.Playback();

        Assert.Equal(0, world.Count);
    }

    [Fact]
    public void CreatedEntitiesAppearAfterPlayback()
    {
        var world = new World();
        var commands = new CommandBuffer(world);

        var deferred = commands.Create();
        commands.Add(deferred, new Position { X = 5f });

        Assert.Equal(0, world.Count);

        commands.Playback();

        Assert.Equal(1, world.Count);
        foreach (var chunk in world.Query<Position>().Chunks())
        {
            Assert.Equal(5f, chunk.Get<Position>()[0].X);
        }
    }

    [Fact]
    public void DestroyIsAppliedDuringPlayback()
    {
        var world = new World();
        var entity = world.Create();
        var commands = new CommandBuffer(world);

        commands.Destroy(entity);
        Assert.True(world.IsAlive(entity));

        commands.Playback();

        Assert.False(world.IsAlive(entity));
        Assert.Equal(0, world.Count);
    }

    [Fact]
    public void DestroyingAnAlreadyDeadEntityIsIgnored()
    {
        var world = new World();
        var entity = world.Create();
        world.Destroy(entity);
        var commands = new CommandBuffer(world);

        commands.Destroy(entity);
        commands.Playback();

        Assert.Equal(0, world.Count);
    }

    [Fact]
    public void SetAndRemoveAreAppliedToExistingEntities()
    {
        var world = new World();
        var entity = world.Create();
        world.Add(entity, new Position { X = 1f });
        world.Add(entity, new Health { Value = 3 });
        var commands = new CommandBuffer(world);

        commands.Set(entity, new Position { X = 9f });
        commands.Remove<Health>(entity);
        commands.Playback();

        Assert.Equal(9f, world.Get<Position>(entity).X);
        Assert.False(world.Has<Health>(entity));
    }

    [Fact]
    public void BufferIsClearedAfterPlayback()
    {
        var world = new World();
        var commands = new CommandBuffer(world);
        var deferred = commands.Create();
        commands.Add(deferred, new Position());

        commands.Playback();
        Assert.True(commands.IsEmpty);

        commands.Playback();
        Assert.Equal(1, world.Count);
    }

    [Fact]
    public void ClearDropsPendingCommands()
    {
        var world = new World();
        var commands = new CommandBuffer(world);
        commands.Create();

        commands.Clear();
        commands.Playback();

        Assert.Equal(0, world.Count);
    }

    [Fact]
    public void QueuingOnDeadEntityThrowsImmediately()
    {
        var world = new World();
        var entity = world.Create();
        world.Destroy(entity);
        var commands = new CommandBuffer(world);

        Assert.Throws<InvalidOperationException>(() => commands.Add(entity, new Position()));
    }

    [Fact]
    public void IteratingWhileCommandsAreQueuedIsSafe()
    {
        var world = new World();
        for (var i = 0; i < 4; i++)
        {
            var entity = world.Create();
            world.Add(entity, new Position { X = i });
        }

        var commands = new CommandBuffer(world);
        foreach (var chunk in world.Query<Position>().Chunks())
        {
            foreach (var entity in chunk.Entities)
            {
                commands.Destroy(entity);
            }
        }

        commands.Playback();

        Assert.Equal(0, world.Count);
    }
}
