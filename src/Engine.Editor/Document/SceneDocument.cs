using System.Runtime.CompilerServices;
using OpenEngine.Core.ECS;

namespace OpenEngine.Editor.Document;

/// <summary>
/// The editor's retained scene model: named entities with components as plain bytes, plus a
/// stable scene id per entity so saves keep their identity across edit sessions.
/// </summary>
/// <remarks>
/// <para>
/// The document is deliberately not an ECS world (ADR-13): it is a small mutable structure the
/// editor owns, edited only through <see cref="IDocumentCommand"/>s so undo and redo stay exact.
/// Components are stored as bytes — the same layout the scene format carries — so serialization
/// is a straight copy and components this build does not know survive round trips untouched.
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

    /// <summary>Removes the entity and all of its components.</summary>
    public void DeleteEntity(Guid id)
    {
        if (!_entities.Remove(id))
        {
            throw new ArgumentException($"Entity {id} does not exist.", nameof(id));
        }

        _order.Remove(id);
    }

    /// <summary>True when the entity exists.</summary>
    public bool Exists(Guid id) => _entities.ContainsKey(id);

    /// <summary>The entity's name.</summary>
    public string GetName(Guid id) => Entity(id).Name;

    /// <summary>The stable scene id the entity serializes under.</summary>
    public int GetSceneId(Guid id) => Entity(id).SceneId;

    /// <summary>Sets the entity's name.</summary>
    public void Rename(Guid id, string name) => Entity(id).Name = name;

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

/// <summary>One entity of the document: name, stable scene id and component bytes.</summary>
public sealed class DocumentEntity(Guid id, int sceneId, string name)
{
    /// <summary>Document identity of the entity; survives renames but not deletion.</summary>
    public Guid Id { get; } = id;

    /// <summary>Scene id used by the binary scene format.</summary>
    public int SceneId { get; } = sceneId;

    /// <summary>Display name shown in the hierarchy.</summary>
    public string Name { get; set; } = name;

    /// <summary>Component bytes by component id; unregistered ids are kept as-is.</summary>
    public Dictionary<int, byte[]> Components { get; } = [];
}
