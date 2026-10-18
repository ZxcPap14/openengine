namespace OpenEngine.Core.ECS;

/// <summary>
/// A block of entities with the same component set. Component values live in parallel arrays,
/// so iterating a chunk walks memory in order.
/// </summary>
public sealed class Chunk
{
    /// <summary>Entities per chunk.</summary>
    public const int Capacity = 16;

    private readonly Entity[] _entities = new Entity[Capacity];
    private readonly IComponentColumn[] _columns;
    private readonly IComponentColumn?[] _columnsById = new IComponentColumn?[ComponentRegistry.MaxComponents];

    internal Chunk(IComponentColumn[] columns)
    {
        _columns = columns;
        foreach (var column in columns)
        {
            _columnsById[column.ComponentId] = column;
        }
    }

    /// <summary>Number of live entities in this chunk.</summary>
    public int Count { get; internal set; }

    /// <summary>Handles of the live entities, in storage order.</summary>
    public ReadOnlySpan<Entity> Entities => _entities.AsSpan(0, Count);

    /// <summary>Returns the component values of every live entity in this chunk.</summary>
    /// <typeparam name="T">Component type; must be in the chunk's archetype.</typeparam>
    public Span<T> Get<T>()
        where T : unmanaged
    {
        var id = ComponentRegistry.GetId<T>();
        if (_columnsById[id] is not ComponentColumn<T> column)
        {
            throw new InvalidOperationException(
                $"{typeof(T).Name} is not part of this chunk; query the component first.");
        }

        return column.Values(Count);
    }

    /// <summary>Returns a writable reference to one entity's component.</summary>
    public ref T GetRef<T>(int row)
        where T : unmanaged
    {
        var id = ComponentRegistry.GetId<T>();
        if (_columnsById[id] is not ComponentColumn<T> column)
        {
            throw new InvalidOperationException(
                $"{typeof(T).Name} is not part of this chunk; query the component first.");
        }

        return ref column.At(row);
    }

    /// <summary>True when the chunk stores the component.</summary>
    public bool Has<T>()
        where T : unmanaged
    {
        var id = ComponentRegistry.GetId<T>();
        return _columnsById[id] is not null;
    }

    internal Entity EntityAt(int row) => _entities[row];

    internal void SetEntity(int row, Entity entity) => _entities[row] = entity;

    internal void Set<T>(int row, T value)
        where T : unmanaged
    {
        var id = ComponentRegistry.GetId<T>();
        ((ComponentColumn<T>)_columnsById[id]!).At(row) = value;
    }

    internal bool HasComponent(int componentId) => _columnsById[componentId] is not null;

    internal IComponentColumn? Column(int componentId) => _columnsById[componentId];

    internal void MoveRow(int from, int to)
    {
        _entities[to] = _entities[from];
        foreach (var column in _columns)
        {
            column.Copy(from, column, to);
            column.Clear(from);
        }
    }

    internal void ClearRow(int row)
    {
        _entities[row] = default;
        foreach (var column in _columns)
        {
            column.Clear(row);
        }
    }

    internal void CopyComponent(int sourceRow, Chunk destination, int destinationRow, int componentId) =>
        _columnsById[componentId]!.Copy(sourceRow, destination._columnsById[componentId]!, destinationRow);
}
