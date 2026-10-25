namespace OpenEngine.Editor.Document;

/// <summary>An edit that knows how to apply itself and to revert exactly what it applied.</summary>
/// <remarks>
/// Commands capture what they need to undo inside <see cref="Do"/>: the document may have changed
/// between command construction and execution, and the undo must restore the state as it was
/// right before the command ran, not as it was when the command was created. A command cycles
/// Do → Undo → Do: redo re-executes it, so Do throws only when applying it now would be invalid.
/// </remarks>
public interface IDocumentCommand
{
    /// <summary>Applies the edit to the document.</summary>
    void Do(SceneDocument document);

    /// <summary>Reverts the edit; only valid after <see cref="Do"/>.</summary>
    void Undo(SceneDocument document);
}

/// <summary>Creates a new entity with a generated identity.</summary>
public sealed class AddEntityCommand : IDocumentCommand
{
    private readonly Guid _id = Guid.NewGuid();
    private readonly string _name;

    /// <summary>Creates the command; the entity id is fixed here so it can be referenced later.</summary>
    public AddEntityCommand(string name) => _name = name;

    /// <summary>Identity of the entity this command creates.</summary>
    public Guid EntityId => _id;

    /// <inheritdoc />
    public void Do(SceneDocument document)
    {
        if (document.Exists(_id))
        {
            throw new InvalidOperationException($"Entity {_id} already exists; AddEntityCommand cannot run.");
        }

        document.CreateEntity(_id, _name, document.NextFreeSceneId());
    }

    /// <inheritdoc />
    public void Undo(SceneDocument document) => document.DeleteEntity(_id);
}

/// <summary>Deletes an entity, keeping everything needed to bring it back verbatim.</summary>
public sealed class DeleteEntityCommand : IDocumentCommand
{
    private readonly Guid _id;
    private (string Name, int SceneId, Dictionary<int, byte[]> Components)? _captured;

    /// <summary>Creates the command for the entity id.</summary>
    public DeleteEntityCommand(Guid id) => _id = id;

    /// <inheritdoc />
    public void Do(SceneDocument document)
    {
        if (_captured is not null)
        {
            throw new InvalidOperationException("DeleteEntityCommand was already executed.");
        }

        var name = document.GetName(_id);
        var sceneId = document.GetSceneId(_id);
        var components = new Dictionary<int, byte[]>();
        foreach (var componentId in document.ComponentIds(_id).ToArray())
        {
            document.TryGetComponentBytes(_id, componentId, out var bytes);
            components[componentId] = bytes!;
        }

        _captured = (name, sceneId, components);
        document.DeleteEntity(_id);
    }

    /// <inheritdoc />
    public void Undo(SceneDocument document)
    {
        var (name, sceneId, components) = _captured!.Value;
        document.CreateEntity(_id, name, sceneId);
        foreach (var pair in components)
        {
            document.SetComponentBytes(_id, pair.Key, pair.Value);
        }
    }
}

/// <summary>Renames an entity.</summary>
public sealed class RenameEntityCommand : IDocumentCommand
{
    private readonly Guid _id;
    private readonly string _name;
    private string? _previous;

    /// <summary>Creates the command.</summary>
    public RenameEntityCommand(Guid id, string name) => (_id, _name) = (id, name);

    /// <inheritdoc />
    public void Do(SceneDocument document)
    {
        _previous = document.GetName(_id);
        document.Rename(_id, _name);
    }

    /// <inheritdoc />
    public void Undo(SceneDocument document) => document.Rename(_id, _previous!);
}

/// <summary>Adds a component value to an entity.</summary>
public sealed class AddComponentCommand<T> : IDocumentCommand where T : unmanaged
{
    private readonly Guid _id;
    private readonly T _value;

    /// <summary>Creates the command.</summary>
    public AddComponentCommand(Guid id, T value) => (_id, _value) = (id, value);

    /// <inheritdoc />
    public void Do(SceneDocument document) => document.Add(_id, _value);

    /// <inheritdoc />
    public void Undo(SceneDocument document) => document.Remove<T>(_id);
}

/// <summary>Removes a component value from an entity, keeping the bytes for undo.</summary>
public sealed class RemoveComponentCommand<T> : IDocumentCommand where T : unmanaged
{
    private readonly Guid _id;
    private byte[]? _captured;

    /// <summary>Creates the command.</summary>
    public RemoveComponentCommand(Guid id) => _id = id;

    /// <inheritdoc />
    public void Do(SceneDocument document)
    {
        document.TryGetComponentBytes(_id, ComponentId, out _captured);
        document.Remove<T>(_id);
    }

    /// <inheritdoc />
    public void Undo(SceneDocument document)
    {
        if (_captured is not null)
        {
            document.SetComponentBytes(_id, ComponentId, _captured);
        }
    }

    private static int ComponentId => CoreComponentId<T>.Id;
}

/// <summary>Writes a new component value, remembering the previous bytes for undo.</summary>
public sealed class SetComponentCommand<T> : IDocumentCommand where T : unmanaged
{
    private static readonly int ComponentId = CoreComponentId<T>.Id;

    private readonly Guid _id;
    private readonly T _value;
    private byte[]? _previous;

    /// <summary>Creates the command; the component must exist when the command runs.</summary>
    public SetComponentCommand(Guid id, T value) => (_id, _value) = (id, value);

    /// <inheritdoc />
    public void Do(SceneDocument document)
    {
        document.TryGetComponentBytes(_id, ComponentId, out _previous);
        document.Set(_id, _value);
    }

    /// <inheritdoc />
    public void Undo(SceneDocument document)
    {
        if (_previous is null)
        {
            document.Remove<T>(_id);
        }
        else
        {
            document.SetComponentBytes(_id, ComponentId, _previous);
        }
    }
}

/// <summary>Writes raw component bytes, remembering the previous state — including its absence.</summary>
/// <remarks>
/// The inspector works on bytes, not on typed values, so this is its write path: it covers known
/// and unknown component ids alike, and undo restores the exact previous bytes.
/// </remarks>
public sealed class SetComponentBytesCommand : IDocumentCommand
{
    private readonly Guid _id;
    private readonly int _componentId;
    private readonly byte[] _bytes;
    private byte[]? _previous;
    private bool _hadPrevious;

    /// <summary>Creates the command.</summary>
    public SetComponentBytesCommand(Guid id, int componentId, byte[] bytes) =>
        (_id, _componentId, _bytes) = (id, componentId, bytes);

    /// <inheritdoc />
    public void Do(SceneDocument document)
    {
        _hadPrevious = document.TryGetComponentBytes(_id, _componentId, out _previous);
        document.SetComponentBytes(_id, _componentId, _bytes);
    }

    /// <inheritdoc />
    public void Undo(SceneDocument document)
    {
        if (_hadPrevious)
        {
            document.SetComponentBytes(_id, _componentId, _previous!);
        }
        else
        {
            document.RemoveComponentBytes(_id, _componentId);
        }
    }
}

/// <summary>Caches the component id per closed generic type; <c>GetId&lt;T&gt;</c> is not free.</summary>
internal static class CoreComponentId<T> where T : unmanaged
{
    public static readonly int Id = OpenEngine.Core.ECS.ComponentRegistry.GetId<T>();
}
