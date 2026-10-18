namespace OpenEngine.Core.ECS;

/// <summary>Query over chunks that contain all requested components.</summary>
/// <typeparam name="T1">First required component.</typeparam>
public readonly struct Query<T1>
    where T1 : unmanaged
{
    private readonly World _world;
    private readonly ulong _mask;

    internal Query(World world, ulong mask)
    {
        _world = world;
        _mask = mask;
    }

    /// <summary>Chunks that match the query, in creation order.</summary>
    public ChunkEnumerable Chunks() => new(_world, _mask);
}

/// <summary>Query over chunks that contain both components.</summary>
/// <typeparam name="T1">First required component.</typeparam>
/// <typeparam name="T2">Second required component.</typeparam>
public readonly struct Query<T1, T2>
    where T1 : unmanaged
    where T2 : unmanaged
{
    private readonly World _world;
    private readonly ulong _mask;

    internal Query(World world, ulong mask)
    {
        _world = world;
        _mask = mask;
    }

    /// <summary>Chunks that match the query, in creation order.</summary>
    public ChunkEnumerable Chunks() => new(_world, _mask);
}

/// <summary>Query over chunks that contain all three components.</summary>
/// <typeparam name="T1">First required component.</typeparam>
/// <typeparam name="T2">Second required component.</typeparam>
/// <typeparam name="T3">Third required component.</typeparam>
public readonly struct Query<T1, T2, T3>
    where T1 : unmanaged
    where T2 : unmanaged
    where T3 : unmanaged
{
    private readonly World _world;
    private readonly ulong _mask;

    internal Query(World world, ulong mask)
    {
        _world = world;
        _mask = mask;
    }

    /// <summary>Chunks that match the query, in creation order.</summary>
    public ChunkEnumerable Chunks() => new(_world, _mask);
}

/// <summary>Allocates nothing; each enumeration re-walks the archetype list.</summary>
public readonly struct ChunkEnumerable
{
    private readonly World _world;
    private readonly ulong _mask;

    internal ChunkEnumerable(World world, ulong mask)
    {
        _world = world;
        _mask = mask;
    }

    /// <summary>Starts a chunk enumeration.</summary>
    public ChunkEnumerator GetEnumerator() => new(_world, _mask, _world.Version);
}

/// <summary>
/// Enumerates matching chunks. Any structural change while the enumeration is alive throws,
/// because the chunks it points at may have been split, merged or recycled.
/// </summary>
public struct ChunkEnumerator
{
    private readonly World _world;
    private readonly ulong _mask;
    private readonly int _version;
    private int _archetypeIndex;
    private int _chunkIndex;

    internal ChunkEnumerator(World world, ulong mask, int version)
    {
        _world = world;
        _mask = mask;
        _version = version;
        _archetypeIndex = 0;
        _chunkIndex = 0;
        Current = null!;
    }

    /// <summary>Chunk the enumerator points at.</summary>
    public Chunk Current { get; private set; }

    /// <summary>Moves to the next matching chunk.</summary>
    public bool MoveNext()
    {
        if (_world.Version != _version)
        {
            throw new InvalidOperationException(
                "The world changed structurally during iteration. Use CommandBuffer and play it back at a phase boundary.");
        }

        while (_archetypeIndex < _world.Archetypes.Count)
        {
            var archetype = _world.Archetypes[_archetypeIndex];
            if ((archetype.Mask & _mask) != _mask)
            {
                _archetypeIndex++;
                _chunkIndex = 0;
                continue;
            }

            if (_chunkIndex < archetype.Chunks.Count)
            {
                Current = archetype.Chunks[_chunkIndex++];
                return true;
            }

            _archetypeIndex++;
            _chunkIndex = 0;
        }

        Current = null!;
        return false;
    }
}
