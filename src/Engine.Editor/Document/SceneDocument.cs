using System.Runtime.CompilerServices;
using OpenEngine.Core.ECS;

namespace OpenEngine.Editor.Document;

/// <summary>
/// The editor's retained scene model: named entities with components as plain bytes, a parent per
/// entity, and a stable scene id per entity so saves keep their identity across edit sessions.
/// </summary>
/// <remarks>
/// <para>
/// The document is deliberately not an ECS world (ADR-13): it is a small mutable structure the
/// editor owns, edited only through <see cref="IDocumentCommand"/>s so undo and redo stay exact.
/// Components are stored as bytes — the same layout the scene format carries — so serialization
/// is a straight copy and components this build does not know survive round trips untouched.
/// </para>
/// <para>
/// The entity order (<see cref="Entities"/>) is the tree's depth-first order: an entity's
/// descendants occupy a contiguous block right behind it, so the hierarchy panel is a single walk
/// and a subtree move is one block splice. Every mutation keeps that invariant.
/// </para>
/// <para>
/// Typed accessors require the component to be registered in <see cref="ComponentRegistry"/>,
/// exactly like the scene serializer: an unmanaged component without a registry entry has no
/// layout hash and could not be written to a scene safely.
/// </para>
/// </remarks>
public sealed class SceneDocument
{
    private readonly Dictionary<Guid, DocumentEntity> _entities = [];
    private readonly List<Guid> _order = [];
    private int _nextSceneId = 1;

    /// <summary>Entity ids in document order; the order is stable and used by serialization.</summary>
    public IReadOnlyList<Guid> Entities => _order;

    /// <summary>Number of entities in the document.</summary>
    public int Count => _order.Count;

    /// <summary>Creates an entity with a fresh scene id.</summary>
    public Guid CreateEntity(string name)
    {
        var id = Guid.NewGuid();
        CreateEntity(id, name, _nextSceneId++);
        return id;
    }

    /// <summary>
    /// The smallest scene id no entity uses; recomputed so undo cannot leak ids — deleting the
    /// last entity and redoing the add must reproduce the same scene id.
    /// </summary>
    public int NextFreeSceneId()
    {
        var used = new HashSet<int>();
        foreach (var id in _order)
        {
            used.Add(_entities[id].SceneId);
        }

        var candidate = 1;
        while (used.Contains(candidate))
        {
            candidate++;
        }

        return candidate;
    }

    /// <summary>Creates an entity with an explicit scene id; used when reading scenes.</summary>
    public void CreateEntity(Guid id, string name, int sceneId)
    {
        if (sceneId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sceneId), sceneId, "Scene ids are positive.");
        }

        if (_entities.ContainsKey(id))
        {
            throw new ArgumentException($"Entity {id} already exists.", nameof(id));
        }

        _entities[id] = new DocumentEntity(id, sceneId, name);
        _order.Add(id);
        if (sceneId >= _nextSceneId)
        {
            _nextSceneId = sceneId + 1;
        }
    }

    /// <summary>Removes the entity together with all of its descendants.</summary>
    /// <remarks>Deleting a parent deletes its subtree, like every tree editor: children never silently jump to the root.</remarks>
    public void DeleteEntity(Guid id)
    {
        var (start, length) = SubtreeRange(id);
        for (var i = start; i < start + length; i++)
        {
            _entities.Remove(_order[i]);
        }

        _order.RemoveRange(start, length);
    }

    /// <summary>True when the entity exists.</summary>
    public bool Exists(Guid id) => _entities.ContainsKey(id);

    /// <summary>The entity's name.</summary>
    public string GetName(Guid id) => Entity(id).Name;

    /// <summary>The stable scene id the entity serializes under.</summary>
    public int GetSceneId(Guid id) => Entity(id).SceneId;

    /// <summary>Sets the entity's name.</summary>
    public void Rename(Guid id, string name) => Entity(id).Name = name;

    /// <summary>The entity's parent, or null when it is a root.</summary>
    public Guid? GetParent(Guid id) => Entity(id).Parent;

    /// <summary>The entity and all of its descendants, in document order.</summary>
    public IReadOnlyList<Guid> Subtree(Guid id)
    {
        var (start, length) = SubtreeRange(id);
        return _order.GetRange(start, length);
    }

    /// <summary>True when <paramref name="ancestor"/> is the entity's parent or any further ancestor.</summary>
    public bool IsDescendantOf(Guid id, Guid ancestor)
    {
        Entity(ancestor);
        for (var parent = Entity(id).Parent; parent is not null; parent = Entity(parent.Value).Parent)
        {
            if (parent.Value == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Makes the entity the last child of <paramref name="parent"/> — or the last root when the
    /// parent is null — moving its whole subtree.
    /// </summary>
    public void SetParent(Guid id, Guid? parent)
    {
        Entity(id);
        if (parent is not null)
        {
            Entity(parent.Value);
            if (parent.Value == id)
            {
                throw new InvalidOperationException($"Entity {id} cannot be its own parent.");
            }

            if (IsDescendantOf(parent.Value, id))
            {
                throw new InvalidOperationException($"Entity {id} cannot become a child of its own descendant.");
            }
        }

        var block = ExtractSubtree(id, out _);
        var insertAt = parent is null ? _order.Count : EndOfSubtree(parent.Value);
        _order.InsertRange(insertAt, block);
        Entity(id).Parent = parent;
    }

    /// <summary>
    /// Moves the entity's subtree to become the sibling right before <paramref name="beforeSibling"/>,
    /// under that entity's parent.
    /// </summary>
    public void MoveBefore(Guid id, Guid beforeSibling)
    {
        Entity(id);
        Entity(beforeSibling);
        if (beforeSibling == id)
        {
            throw new InvalidOperationException("An entity cannot move before itself.");
        }

        if (IsDescendantOf(beforeSibling, id))
        {
            throw new InvalidOperationException($"Entity {beforeSibling} is inside the moved subtree.");
        }

        var newParent = Entity(beforeSibling).Parent;
        var block = ExtractSubtree(id, out _);
        _order.InsertRange(_order.IndexOf(beforeSibling), block);
        Entity(id).Parent = newParent;
    }

    /// <summary>Number of components on the entity, including unknown ones.</summary>
    public int ComponentCount(Guid id) => Entity(id).Components.Count;

    /// <summary>True when the entity carries the component.</summary>
    public bool Has<T>(Guid id) where T : unmanaged => Entity(id).Components.ContainsKey(Id<T>());

    /// <summary>Reads the component value.</summary>
    public T Get<T>(Guid id) where T : unmanaged
    {
        var componentId = Id<T>();
        var entity = Entity(id);
        if (!entity.Components.TryGetValue(componentId, out var bytes))
        {
            throw new InvalidOperationException($"Entity {entity.Name} has no component {typeof(T).Name}.");
        }

        return MemoryMarshalRead<T>(bytes, entity.Name, componentId);
    }

    /// <summary>Attempts to read the component value.</summary>
    public bool TryGet<T>(Guid id, out T value) where T : unmanaged
    {
        if (Entity(id).Components.TryGetValue(Id<T>(), out var bytes))
        {
            value = MemoryMarshalRead<T>(bytes, Entity(id).Name, Id<T>());
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Adds the component to the entity; the entity must not have it yet.</summary>
    public void Add<T>(Guid id, T value) where T : unmanaged
    {
        var componentId = Id<T>();
        var entity = Entity(id);
        if (!entity.Components.TryAdd(componentId, Marshal(value)))
        {
            throw new InvalidOperationException($"Entity {entity.Name} already has component {typeof(T).Name}.");
        }
    }

    /// <summary>Removes the component; returns false when it was not there.</summary>
    public bool Remove<T>(Guid id) where T : unmanaged => Entity(id).Components.Remove(Id<T>());

    /// <summary>Writes the component value; the component must already exist.</summary>
    public void Set<T>(Guid id, T value) where T : unmanaged
    {
        var componentId = Id<T>();
        var entity = Entity(id);
        if (!entity.Components.ContainsKey(componentId))
        {
            throw new InvalidOperationException($"Entity {entity.Name} has no component {typeof(T).Name}.");
        }

        entity.Components[componentId] = Marshal(value);
    }

    /// <summary>Stores raw component bytes; used for unknown components and by undo.</summary>
    public void SetComponentBytes(Guid id, int componentId, byte[] bytes)
    {
        Entity(id).Components[componentId] = bytes;
    }

    /// <summary>Removes raw component bytes by component id; returns false when absent.</summary>
    public bool RemoveComponentBytes(Guid id, int componentId) => Entity(id).Components.Remove(componentId);

    /// <summary>Attempts to read raw component bytes by component id.</summary>
    public bool TryGetComponentBytes(Guid id, int componentId, out byte[]? bytes) =>
        Entity(id).Components.TryGetValue(componentId, out bytes);

    /// <summary>Component ids present on the entity, in registration order.</summary>
    public IEnumerable<int> ComponentIds(Guid id) => Entity(id).Components.Keys;

    /// <summary>Index and length of the entity's contiguous block in <see cref="Entities"/>.</summary>
    internal (int Start, int Length) SubtreeRange(Guid id)
    {
        var start = _order.IndexOf(id);
        if (start < 0)
        {
            throw new ArgumentException($"Entity {id} does not exist.", nameof(id));
        }

        var depth = Depth(id);
        var end = start + 1;
        while (end < _order.Count && Depth(_order[end]) > depth)
        {
            end++;
        }

        return (start, end - start);
    }

    /// <summary>
    /// Restores a subtree block: places it at the exact index it occupied before an edit and sets
    /// its parent. Undo uses this to invert a move exactly; every public mutation keeps the
    /// document in depth-first order, so the caller only ever replays a previously valid placement.
    /// </summary>
    internal void InsertSubtreeAt(Guid id, Guid? parent, int index)
    {
        Entity(id);
        if (parent is not null)
        {
            Entity(parent.Value);
        }

        var block = ExtractSubtree(id, out _);
        if (index < 0 || index > _order.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "The insert index is outside the document.");
        }

        _order.InsertRange(index, block);
        Entity(id).Parent = parent;
    }

    /// <summary>Sets the parent link without moving anything; the delete undo rebuilds a block in place first.</summary>
    internal void SetParentValue(Guid id, Guid? parent) => Entity(id).Parent = parent;

    private List<Guid> ExtractSubtree(Guid id, out int start)
    {
        var (blockStart, length) = SubtreeRange(id);
        start = blockStart;
        var block = _order.GetRange(blockStart, length);
        _order.RemoveRange(blockStart, length);
        return block;
    }

    private int EndOfSubtree(Guid id)
    {
        var (start, length) = SubtreeRange(id);
        return start + length;
    }

    private int Depth(Guid id)
    {
        var depth = 0;
        for (var parent = Entity(id).Parent; parent is not null; parent = Entity(parent.Value).Parent)
        {
            depth++;
        }

        return depth;
    }

    private DocumentEntity Entity(Guid id) =>
        _entities.TryGetValue(id, out var entity)
            ? entity
            : throw new ArgumentException($"Entity {id} does not exist.", nameof(id));

    private static int Id<T>() where T : unmanaged => ComponentRegistry.GetId<T>();

    private static byte[] Marshal<T>(T value) where T : unmanaged
    {
        var bytes = new byte[Unsafe.SizeOf<T>()];
        Unsafe.As<byte, T>(ref bytes[0]) = value;
        return bytes;
    }

    private static T MemoryMarshalRead<T>(byte[] bytes, string entityName, int componentId) where T : unmanaged
    {
        if (bytes.Length != Unsafe.SizeOf<T>())
        {
            throw new InvalidOperationException(
                $"Component {componentId} of entity {entityName} is {bytes.Length} bytes, {typeof(T).Name} needs {Unsafe.SizeOf<T>()}.");
        }

        return Unsafe.As<byte, T>(ref bytes[0]);
    }
}

/// <summary>One entity of the document: name, stable scene id, optional parent and component bytes.</summary>
public sealed class DocumentEntity(Guid id, int sceneId, string name)
{
    /// <summary>Document identity of the entity; survives renames but not deletion.</summary>
    public Guid Id { get; } = id;

    /// <summary>Scene id used by the binary scene format.</summary>
    public int SceneId { get; } = sceneId;

    /// <summary>Display name shown in the hierarchy.</summary>
    public string Name { get; set; } = name;

    /// <summary>Parent entity, or null for a root; the hierarchy panel renders the document as a tree of these.</summary>
    public Guid? Parent { get; set; }

    /// <summary>Component bytes by component id; unregistered ids are kept as-is.</summary>
    public Dictionary<int, byte[]> Components { get; } = [];
}
