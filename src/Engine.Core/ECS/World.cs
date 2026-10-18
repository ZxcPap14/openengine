namespace OpenEngine.Core.ECS;

/// <summary>
/// The entity world: entity slots, archetypes, component storage and queries.
/// </summary>
/// <remarks>
/// <para>
/// Storage is archetype based: entities with the same component set share a chunk list, and each
/// component lives in a contiguous array inside a chunk of <see cref="Chunk.Capacity"/> entities.
/// A query hands out chunks, so a system sees spans, not objects.
/// </para>
/// <para>
/// Structural changes (create, destroy, add, remove) bump <see cref="Version"/> and invalidate
/// iteration. During a query, use <see cref="CommandBuffer"/> and play it back at a phase
/// boundary; changing the world mid-iteration throws instead of corrupting the spans.
/// </para>
/// </remarks>
public sealed class World
{
    private const int DefaultCapacity = 256;

    private readonly Dictionary<ulong, Archetype> _archetypesByMask = [];
    private readonly List<Archetype> _archetypes = [];
    private readonly List<int> _freeIndices = [];

    private Archetype?[] _entityArchetype = new Archetype?[DefaultCapacity];
    private Chunk?[] _entityChunk = new Chunk?[DefaultCapacity];
    private int[] _entityRow = new int[DefaultCapacity];
    private uint[] _generations = new uint[DefaultCapacity];
    private bool[] _alive = new bool[DefaultCapacity];
    private int _nextIndex = 1;

    /// <summary>Number of live entities.</summary>
    public int Count { get; private set; }

    /// <summary>Increments on every structural change; iteration throws when it moves.</summary>
    public int Version { get; private set; }

    /// <summary>Number of archetypes created so far.</summary>
    public int ArchetypeCount => _archetypes.Count;

    /// <summary>Archetypes in creation order; used by query enumerators.</summary>
    internal List<Archetype> Archetypes => _archetypes;

    /// <summary>Creates an entity with no components.</summary>
    public Entity Create()
    {
        int index;
        if (_freeIndices.Count > 0)
        {
            index = _freeIndices[^1];
            _freeIndices.RemoveAt(_freeIndices.Count - 1);
        }
        else
        {
            index = _nextIndex++;
            EnsureCapacity(index + 1);
        }

        var entity = new Entity((uint)index, _generations[index]);
        var archetype = GetOrCreateArchetype(0);
        var chunk = archetype.Add(entity, out var row);

        _alive[index] = true;
        _entityArchetype[index] = archetype;
        _entityChunk[index] = chunk;
        _entityRow[index] = row;
        Count++;
        Version++;
        return entity;
    }

    /// <summary>True when the handle refers to a live entity of this world.</summary>
    public bool IsAlive(Entity entity)
    {
        if (!entity.IsValid || entity.Index >= _alive.Length || !_alive[entity.Index])
        {
            return false;
        }

        return _generations[entity.Index] == entity.Generation;
    }

    /// <summary>Destroys an entity and bumps its generation.</summary>
    public void Destroy(Entity entity)
    {
        var index = Resolve(entity);
        var archetype = _entityArchetype[index]!;
        var chunk = _entityChunk[index]!;
        archetype.Remove(chunk, _entityRow[index], this);

        _alive[index] = false;
        _entityArchetype[index] = null;
        _entityChunk[index] = null;
        _generations[index]++;
        _freeIndices.Add(index);
        Count--;
        Version++;
    }

    /// <summary>True when the entity has the component.</summary>
    public bool Has<T>(Entity entity)
        where T : unmanaged
    {
        var index = Resolve(entity);
        var id = ComponentRegistry.GetId<T>();
        return (_entityArchetype[index]!.Mask & (1UL << id)) != 0;
    }

    /// <summary>Returns a writable reference to the component.</summary>
    /// <exception cref="InvalidOperationException">The entity is dead or lacks the component.</exception>
    public ref T Get<T>(Entity entity)
        where T : unmanaged
    {
        var index = Resolve(entity);
        var id = ComponentRegistry.GetId<T>();
        if ((_entityArchetype[index]!.Mask & (1UL << id)) == 0)
        {
            throw new InvalidOperationException($"{entity} has no {typeof(T).Name}.");
        }

        return ref _entityChunk[index]!.GetRef<T>(_entityRow[index]);
    }

    /// <summary>Adds a component and moves the entity to the matching archetype.</summary>
    public void Add<T>(Entity entity, T value)
        where T : unmanaged
    {
        var index = Resolve(entity);
        var id = ComponentRegistry.GetId<T>();
        var current = _entityArchetype[index]!;
        if ((current.Mask & (1UL << id)) != 0)
        {
            throw new InvalidOperationException($"{entity} already has {typeof(T).Name}.");
        }

        var target = GetOrCreateArchetype(current.Mask | (1UL << id));
        MoveTo(index, target);
        _entityChunk[index]!.Set(_entityRow[index], value);
        Version++;
    }

    /// <summary>Adds a component that is already default-initialized.</summary>
    public void Add<T>(Entity entity)
        where T : unmanaged => Add(entity, default(T));

    /// <summary>Removes a component; returns false when the entity did not have it.</summary>
    public bool Remove<T>(Entity entity)
        where T : unmanaged
    {
        var index = Resolve(entity);
        var id = ComponentRegistry.GetId<T>();
        var current = _entityArchetype[index]!;
        if ((current.Mask & (1UL << id)) == 0)
        {
            return false;
        }

        var target = GetOrCreateArchetype(current.Mask & ~(1UL << id));
        MoveTo(index, target);
        Version++;
        return true;
    }

    /// <summary>Overwrites a component; the entity must already have it.</summary>
    public void Set<T>(Entity entity, T value)
        where T : unmanaged
    {
        var index = Resolve(entity);
        var id = ComponentRegistry.GetId<T>();
        if ((_entityArchetype[index]!.Mask & (1UL << id)) == 0)
        {
            throw new InvalidOperationException($"{entity} has no {typeof(T).Name}.");
        }

        _entityChunk[index]!.Set(_entityRow[index], value);
    }

    /// <summary>Queries chunks that contain <typeparamref name="T1"/>.</summary>
    public Query<T1> Query<T1>()
        where T1 : unmanaged => new(this, Mask<T1>());

    /// <summary>Queries chunks that contain both components.</summary>
    public Query<T1, T2> Query<T1, T2>()
        where T1 : unmanaged
        where T2 : unmanaged => new(this, Mask<T1>() | Mask<T2>());

    /// <summary>Queries chunks that contain all three components.</summary>
    public Query<T1, T2, T3> Query<T1, T2, T3>()
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged => new(this, Mask<T1>() | Mask<T2>() | Mask<T3>());

    /// <summary>Iterates raw chunks for the given mask; used by queries and tests.</summary>
    internal ChunkEnumerable Chunks(ulong mask) => new(this, mask);

    /// <summary>Called by an archetype when a row was swapped, to keep entity records in sync.</summary>
    internal void OnRowMoved(Chunk chunk, int row)
    {
        var moved = chunk.EntityAt(row);
        _entityChunk[moved.Index] = chunk;
        _entityRow[moved.Index] = row;
    }

    /// <summary>Number of live chunks in the world, including empty archetypes.</summary>
    internal int ChunkCount()
    {
        var count = 0;
        foreach (var archetype in _archetypes)
        {
            count += archetype.Chunks.Count;
        }

        return count;
    }

    private static ulong Mask<T>()
        where T : unmanaged => 1UL << ComponentRegistry.GetId<T>();

    private void MoveTo(int index, Archetype target)
    {
        var source = _entityArchetype[index]!;
        var sourceChunk = _entityChunk[index]!;
        var sourceRow = _entityRow[index];
        var entity = sourceChunk.EntityAt(sourceRow);

        var destinationChunk = target.Add(entity, out var destinationRow);
        if (target != source)
        {
            target.CopySharedFrom(sourceChunk, sourceRow, destinationChunk, destinationRow);
        }

        source.Remove(sourceChunk, sourceRow, this);

        _entityArchetype[index] = target;
        _entityChunk[index] = destinationChunk;
        _entityRow[index] = destinationRow;
    }

    private Archetype GetOrCreateArchetype(ulong mask)
    {
        if (_archetypesByMask.TryGetValue(mask, out var existing))
        {
            return existing;
        }

        var ids = new List<int>();
        for (var id = 0; id < ComponentRegistry.MaxComponents; id++)
        {
            if ((mask & (1UL << id)) != 0)
            {
                ids.Add(id);
            }
        }

        var archetype = new Archetype(mask, [.. ids]);
        _archetypesByMask.Add(mask, archetype);
        _archetypes.Add(archetype);
        return archetype;
    }

    private int Resolve(Entity entity)
    {
        if (!entity.IsValid || entity.Index >= _alive.Length || !_alive[entity.Index])
        {
            throw new InvalidOperationException($"{entity} is not alive in this world.");
        }

        if (_generations[entity.Index] != entity.Generation)
        {
            throw new InvalidOperationException(
                $"{entity} is stale: the slot was reused with generation {_generations[entity.Index]}.");
        }

        return (int)entity.Index;
    }

    private void EnsureCapacity(int required)
    {
        if (_alive.Length >= required)
        {
            return;
        }

        var capacity = System.Math.Max(required, _alive.Length * 2);
        Array.Resize(ref _entityArchetype, capacity);
        Array.Resize(ref _entityChunk, capacity);
        Array.Resize(ref _entityRow, capacity);
        Array.Resize(ref _generations, capacity);
        Array.Resize(ref _alive, capacity);
    }
}
