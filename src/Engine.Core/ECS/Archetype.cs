namespace OpenEngine.Core.ECS;

/// <summary>
/// Entities that share one component set, stored as a list of chunks.
/// </summary>
internal sealed class Archetype
{
    private readonly int[] _componentIds;

    public Archetype(ulong mask, int[] componentIds)
    {
        Mask = mask;
        _componentIds = componentIds;
    }

    /// <summary>Bit mask of component ids that every entity in this archetype has.</summary>
    public ulong Mask { get; }

    /// <summary>Sorted component ids stored here.</summary>
    public ReadOnlySpan<int> ComponentIds => _componentIds;

    /// <summary>Chunks in allocation order.</summary>
    public List<Chunk> Chunks { get; } = [];

    /// <summary>Number of live entities across all chunks.</summary>
    public int Count { get; private set; }

    /// <summary>Adds an entity and reports where it landed.</summary>
    public Chunk Add(Entity entity, out int row)
    {
        var chunk = Chunks.Count > 0 && Chunks[^1].Count < Chunk.Capacity ? Chunks[^1] : NewChunk();
        row = chunk.Count;
        chunk.SetEntity(row, entity);
        chunk.Count++;
        Count++;
        return chunk;
    }

    /// <summary>Removes an entity from the chunk, swapping the last row into its place.</summary>
    public void Remove(Chunk chunk, int row, World world)
    {
        var last = chunk.Count - 1;
        if (row != last)
        {
            chunk.MoveRow(last, row);
            world.OnRowMoved(chunk, row);
        }

        chunk.ClearRow(last);
        chunk.Count--;
        Count--;

        if (chunk.Count == 0)
        {
            Chunks.Remove(chunk);
        }
    }

    /// <summary>Copies the components shared with another archetype into an already allocated row.</summary>
    public void CopySharedFrom(Chunk source, int sourceRow, Chunk destination, int destinationRow)
    {
        foreach (var id in _componentIds)
        {
            if (source.HasComponent(id))
            {
                source.CopyComponent(sourceRow, destination, destinationRow, id);
            }
        }
    }

    /// <summary>True when a chunk of this archetype stores the component id.</summary>
    public bool HasComponent(int id) => (Mask & (1UL << id)) != 0;

    private Chunk NewChunk()
    {
        var columns = new IComponentColumn[_componentIds.Length];
        for (var i = 0; i < _componentIds.Length; i++)
        {
            var id = _componentIds[i];
            var info = ComponentRegistry.GetInfo(id)
                ?? throw new InvalidOperationException($"Component id {id} is not registered.");
            var columnType = typeof(ComponentColumn<>).MakeGenericType(info.Type);
            columns[i] = (IComponentColumn)Activator.CreateInstance(columnType, id, Chunk.Capacity)!;
        }

        var chunk = new Chunk(columns);
        Chunks.Add(chunk);
        return chunk;
    }
}
