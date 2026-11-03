using OpenEngine.Core.Assets;
using OpenEngine.Core.ECS;
using Xunit;

namespace OpenEngine.Core.Tests;

/// <summary>Components shared by the ECS tests; ids are explicit so tests never race the registry.</summary>
public struct Position
{
    public float X;
    public float Y;
}

/// <summary>Velocity in units per second.</summary>
public struct Velocity
{
    public float X;
    public float Y;
}

/// <summary>Single integer health value.</summary>
public struct Health
{
    public int Value;
}

/// <summary>Marker component with no data.</summary>
public struct Frozen
{
}

/// <summary>Component with tail byte fields: its marshal size differs from its packed size.</summary>
public struct Tagged
{
    public int Value;
    public byte Flag;
}

/// <summary>Component that points at two assets; the second reference stays empty in most tests.</summary>
public struct SpriteAsset
{
    public AssetRef Sprite;
    public AssetRef Sound;
}

/// <summary>Registers the test components once, with fixed ids, before any test runs.</summary>
public static class EcsTestComponents
{
    /// <summary>Forces registration by touching the type.</summary>
    public static void Ensure()
    {
        ComponentRegistry.Register<Position>(0);
        ComponentRegistry.Register<Velocity>(1);
        ComponentRegistry.Register<Health>(2);
        ComponentRegistry.Register<Frozen>(3);
        ComponentRegistry.Register<Tagged>(4);
        ComponentRegistry.Register<SpriteAsset>(5);
    }
}

/// <summary>
/// Serialised because <see cref="ComponentRegistry"/> is process-wide state.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EcsTestSuite
{
    /// <summary>Collection name.</summary>
    public const string Name = "ecs";

    static EcsTestSuite() => EcsTestComponents.Ensure();
}

[Collection(EcsTestSuite.Name)]
public sealed class WorldTests
{
    public WorldTests() => EcsTestComponents.Ensure();

    [Fact]
    public void FreshWorldHasNoEntities()
    {
        var world = new World();

        Assert.Equal(0, world.Count);
        Assert.False(Entity.None.IsValid);
        Assert.False(world.IsAlive(Entity.None));
    }

    [Fact]
    public void CreatedEntityIsAlive()
    {
        var world = new World();

        var entity = world.Create();

        Assert.True(entity.IsValid);
        Assert.True(world.IsAlive(entity));
        Assert.Equal(1, world.Count);
    }

    [Fact]
    public void DestroyedHandleIsStaleAfterSlotReuse()
    {
        var world = new World();
        var first = world.Create();
        world.Destroy(first);
        var second = world.Create();

        Assert.Equal(first.Index, second.Index);
        Assert.NotEqual(first.Generation, second.Generation);
        Assert.False(world.IsAlive(first));
        Assert.True(world.IsAlive(second));
        Assert.Throws<InvalidOperationException>(() => world.Get<Position>(first));
    }

    [Fact]
    public void DestroyingAStaleHandleThrows()
    {
        var world = new World();
        var entity = world.Create();
        world.Destroy(entity);

        Assert.Throws<InvalidOperationException>(() => world.Destroy(entity));
    }

    [Fact]
    public void AddingComponentMovesEntityAndPreservesTheRest()
    {
        var world = new World();
        var entity = world.Create();
        world.Add(entity, new Position { X = 3f, Y = 4f });

        world.Add(entity, new Velocity { X = 1f, Y = 2f });

        Assert.True(world.Has<Position>(entity));
        Assert.True(world.Has<Velocity>(entity));
        Assert.Equal(3f, world.Get<Position>(entity).X);
        Assert.Equal(2f, world.Get<Velocity>(entity).Y);
    }

    [Fact]
    public void RemovingComponentKeepsEntityAlive()
    {
        var world = new World();
        var entity = world.Create();
        world.Add(entity, new Position { X = 1f });
        world.Add(entity, new Health { Value = 5 });

        Assert.True(world.Remove<Health>(entity));

        Assert.True(world.IsAlive(entity));
        Assert.False(world.Has<Health>(entity));
        Assert.True(world.Has<Position>(entity));
        Assert.False(world.Remove<Health>(entity));
    }

    [Fact]
    public void AddingSameComponentTwiceThrows()
    {
        var world = new World();
        var entity = world.Create();
        world.Add(entity, new Health { Value = 1 });

        Assert.Throws<InvalidOperationException>(() => world.Add(entity, new Health { Value = 2 }));
    }

    [Fact]
    public void GetThrowsForMissingComponent()
    {
        var world = new World();
        var entity = world.Create();

        Assert.Throws<InvalidOperationException>(() => world.Get<Position>(entity));
    }

    [Fact]
    public void QueryReturnsOnlyMatchingChunks()
    {
        var world = new World();
        var moving = world.Create();
        world.Add(moving, new Position());
        world.Add(moving, new Velocity());
        var still = world.Create();
        world.Add(still, new Position());

        var seen = new List<Entity>();
        foreach (var chunk in world.Query<Position, Velocity>().Chunks())
        {
            seen.AddRange(chunk.Entities.ToArray());
        }

        Assert.Equal([moving], seen);
        Assert.DoesNotContain(still, seen);
    }

    [Fact]
    public void QuerySplitsIntoChunksOfSixteen()
    {
        var world = new World();
        for (var i = 0; i < 17; i++)
        {
            var entity = world.Create();
            world.Add(entity, new Position { X = i });
        }

        var sizes = new List<int>();
        foreach (var chunk in world.Query<Position>().Chunks())
        {
            sizes.Add(chunk.Count);
        }

        Assert.Equal([Chunk.Capacity, 1], sizes);
    }

    [Fact]
    public void ComponentSpansFollowChunkOrder()
    {
        var world = new World();
        for (var i = 0; i < 5; i++)
        {
            var entity = world.Create();
            world.Add(entity, new Position { X = i, Y = -i });
        }

        var total = 0f;
        foreach (var chunk in world.Query<Position>().Chunks())
        {
            var positions = chunk.Get<Position>();
            for (var i = 0; i < positions.Length; i++)
            {
                total += positions[i].X;
            }
        }

        Assert.Equal(10f, total);
    }

    [Fact]
    public void DestroySwapsLastRowAndKeepsRecordsValid()
    {
        var world = new World();
        var entities = new Entity[3];
        for (var i = 0; i < entities.Length; i++)
        {
            entities[i] = world.Create();
            world.Add(entities[i], new Position { X = i });
        }

        world.Destroy(entities[0]);

        Assert.False(world.IsAlive(entities[0]));
        Assert.Equal(1f, world.Get<Position>(entities[1]).X);
        Assert.Equal(2f, world.Get<Position>(entities[2]).X);
        Assert.Equal(2, world.Count);

        var alive = 0;
        foreach (var chunk in world.Query<Position>().Chunks())
        {
            alive += chunk.Count;
        }

        Assert.Equal(2, alive);
    }

    [Fact]
    public void StructuralChangeDuringIterationThrows()
    {
        var world = new World();
        var entity = world.Create();
        world.Add(entity, new Position());

        Assert.Throws<InvalidOperationException>(() =>
        {
            foreach (var chunk in world.Query<Position>().Chunks())
            {
                world.Create();
            }
        });
    }

    [Fact]
    public void TenThousandEntitiesAreIteratedInOnePass()
    {
        var world = new World();
        for (var i = 0; i < 10_000; i++)
        {
            var entity = world.Create();
            world.Add(entity, new Position { X = i });
            world.Add(entity, new Velocity { X = 1 });
        }

        var count = 0;
        foreach (var chunk in world.Query<Position, Velocity>().Chunks())
        {
            count += chunk.Count;
        }

        Assert.Equal(10_000, count);
        Assert.Equal(10_000, world.Count);
    }

    [Fact]
    public void ArchetypeCountMatchesDistinctComponentSets()
    {
        var world = new World();
        var a = world.Create();
        var b = world.Create();
        world.Add(a, new Position());
        world.Add(b, new Position());
        world.Add(b, new Health());

        Assert.Equal(3, world.ArchetypeCount);
    }

    [Fact]
    public void RemoveKeepsEntityInAQueryItStillMatches()
    {
        var world = new World();
        var entity = world.Create();
        world.Add(entity, new Position { X = 7f });
        world.Add(entity, new Velocity());
        world.Add(entity, new Frozen());

        world.Remove<Frozen>(entity);

        foreach (var chunk in world.Query<Position, Velocity>().Chunks())
        {
            Assert.Equal(entity, chunk.Entities[0]);
            Assert.Equal(7f, chunk.Get<Position>()[0].X);
        }
    }
}
