namespace OpenEngine.Core.ECS;

/// <summary>
/// Handle to an entity that will exist after the command buffer is played back.
/// </summary>
public readonly struct DeferredEntity
{
    internal DeferredEntity(int slot) => Slot = slot;

    internal int Slot { get; }

    /// <summary>False for <see cref="None"/>.</summary>
    public bool IsValid => Slot >= 0;

    /// <summary>The invalid deferred handle.</summary>
    public static DeferredEntity None => new(-1);
}

/// <summary>
/// Queues structural changes so they can be applied at a phase boundary.
/// </summary>
/// <remarks>
/// <para>
/// Iterating chunks while creating or destroying entities would invalidate the spans a system
/// holds. Systems therefore write commands here and the frame applies them once, in this order:
/// creates, destroys, removes, adds, sets. The order is fixed, so the result does not depend on
/// dictionary iteration.
/// </para>
/// <para>
/// Queues are typed and reused, so a steady frame does not allocate once the lists have grown.
/// </para>
/// </remarks>
public sealed class CommandBuffer
{
    private readonly World _world;
    private readonly List<Entity> _created = [];
    private readonly List<Entity> _resolved = [];
    private readonly List<Entity> _destroyed = [];
    private readonly Dictionary<int, ICommandQueue> _adds = [];
    private readonly Dictionary<int, ICommandQueue> _removes = [];
    private readonly Dictionary<int, ICommandQueue> _sets = [];

    /// <summary>Creates a buffer that plays back into the given world.</summary>
    public CommandBuffer(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _world = world;
    }

    /// <summary>Queues an entity creation and returns a handle that resolves during playback.</summary>
    public DeferredEntity Create()
    {
        var slot = _created.Count;
        _created.Add(Entity.None);
        return new DeferredEntity(slot);
    }

    /// <summary>Queues entity destruction.</summary>
    public void Destroy(Entity entity) => _destroyed.Add(entity);

    /// <summary>Queues adding a component to a deferred entity.</summary>
    public void Add<T>(DeferredEntity entity, T value)
        where T : unmanaged => GetAddQueue<T>().Items.Add(new(Entity.None, entity.Slot, value));

    /// <summary>Queues adding a component to an existing entity.</summary>
    public void Add<T>(Entity entity, T value)
        where T : unmanaged
    {
        EnsureExists(entity);
        GetAddQueue<T>().Items.Add(new(entity, -1, value));
    }

    /// <summary>Queues removing a component from a deferred entity.</summary>
    public void Remove<T>(DeferredEntity entity)
        where T : unmanaged => GetRemoveQueue<T>().Items.Add(new(Entity.None, entity.Slot));

    /// <summary>Queues removing a component from an existing entity.</summary>
    public void Remove<T>(Entity entity)
        where T : unmanaged
    {
        EnsureExists(entity);
        GetRemoveQueue<T>().Items.Add(new(entity, -1));
    }

    /// <summary>Queues overwriting a component on a deferred entity.</summary>
    public void Set<T>(DeferredEntity entity, T value)
        where T : unmanaged => GetSetQueue<T>().Items.Add(new(Entity.None, entity.Slot, value));

    /// <summary>Queues overwriting a component on an existing entity.</summary>
    public void Set<T>(Entity entity, T value)
        where T : unmanaged
    {
        EnsureExists(entity);
        GetSetQueue<T>().Items.Add(new(entity, -1, value));
    }

    /// <summary>True when nothing was queued.</summary>
    public bool IsEmpty =>
        _created.Count == 0
        && _destroyed.Count == 0
        && !AnyQueued(_adds)
        && !AnyQueued(_removes)
        && !AnyQueued(_sets);

    /// <summary>Applies every queued command to the world and clears the buffer.</summary>
    public void Playback()
    {
        if (IsEmpty)
        {
            return;
        }

        _resolved.Clear();
        foreach (var _ in _created)
        {
            _resolved.Add(_world.Create());
        }

        foreach (var entity in _destroyed)
        {
            if (_world.IsAlive(entity))
            {
                _world.Destroy(entity);
            }
        }

        Playback(_removes);
        Playback(_adds);
        Playback(_sets);
        Clear();
    }

    /// <summary>Drops queued commands without applying them.</summary>
    public void Clear()
    {
        _created.Clear();
        _resolved.Clear();
        _destroyed.Clear();
        foreach (var queue in _adds.Values)
        {
            queue.Clear();
        }

        foreach (var queue in _removes.Values)
        {
            queue.Clear();
        }

        foreach (var queue in _sets.Values)
        {
            queue.Clear();
        }
    }

    private static Entity Resolve(Entity entity, int slot, IReadOnlyList<Entity> resolved) =>
        slot >= 0 ? resolved[slot] : entity;

    private void Playback(Dictionary<int, ICommandQueue> queues)
    {
        foreach (var queue in queues.Values)
        {
            queue.Playback(_world, _resolved);
        }
    }

    private void EnsureExists(Entity entity)
    {
        if (!_world.IsAlive(entity))
        {
            throw new InvalidOperationException($"{entity} is not alive in this world.");
        }
    }

    private AddQueue<T> GetAddQueue<T>()
        where T : unmanaged
    {
        var id = ComponentRegistry.GetId<T>();
        if (!_adds.TryGetValue(id, out var queue))
        {
            queue = new AddQueue<T>();
            _adds.Add(id, queue);
        }

        return (AddQueue<T>)queue;
    }

    private SetQueue<T> GetSetQueue<T>()
        where T : unmanaged
    {
        var id = ComponentRegistry.GetId<T>();
        if (!_sets.TryGetValue(id, out var queue))
        {
            queue = new SetQueue<T>();
            _sets.Add(id, queue);
        }

        return (SetQueue<T>)queue;
    }

    private RemoveQueue<T> GetRemoveQueue<T>()
        where T : unmanaged
    {
        var id = ComponentRegistry.GetId<T>();
        if (!_removes.TryGetValue(id, out var queue))
        {
            queue = new RemoveQueue<T>();
            _removes.Add(id, queue);
        }

        return (RemoveQueue<T>)queue;
    }

    private static bool AnyQueued(Dictionary<int, ICommandQueue> queues)
    {
        foreach (var queue in queues.Values)
        {
            if (!queue.IsEmpty)
            {
                return true;
            }
        }

        return false;
    }

    private interface ICommandQueue
    {
        bool IsEmpty { get; }

        void Playback(World world, IReadOnlyList<Entity> resolved);

        void Clear();
    }

    private sealed class AddQueue<T> : ICommandQueue
        where T : unmanaged
    {
        public List<Item> Items { get; } = [];

        public bool IsEmpty => Items.Count == 0;

        public void Playback(World world, IReadOnlyList<Entity> resolved)
        {
            foreach (var item in Items)
            {
                world.Add(Resolve(item.Entity, item.Slot, resolved), item.Value);
            }
        }

        public void Clear() => Items.Clear();

        public readonly record struct Item(Entity Entity, int Slot, T Value);
    }

    private sealed class SetQueue<T> : ICommandQueue
        where T : unmanaged
    {
        public List<Item> Items { get; } = [];

        public bool IsEmpty => Items.Count == 0;

        public void Playback(World world, IReadOnlyList<Entity> resolved)
        {
            foreach (var item in Items)
            {
                world.Set(Resolve(item.Entity, item.Slot, resolved), item.Value);
            }
        }

        public void Clear() => Items.Clear();

        public readonly record struct Item(Entity Entity, int Slot, T Value);
    }

    private sealed class RemoveQueue<T> : ICommandQueue
        where T : unmanaged
    {
        public List<Item> Items { get; } = [];

        public bool IsEmpty => Items.Count == 0;

        public void Playback(World world, IReadOnlyList<Entity> resolved)
        {
            foreach (var item in Items)
            {
                world.Remove<T>(Resolve(item.Entity, item.Slot, resolved));
            }
        }

        public void Clear() => Items.Clear();

        public readonly record struct Item(Entity Entity, int Slot);
    }
}
