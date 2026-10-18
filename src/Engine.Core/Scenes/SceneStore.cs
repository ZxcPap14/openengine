using OpenEngine.Core.ECS;

namespace OpenEngine.Core.Scenes;

/// <summary>
/// Keeps scene identity across a save/load cycle: entity ids and raw components of types this
/// build did not understand.
/// </summary>
/// <remarks>
/// <para>
/// A world has no notion of "scene id": ids exist only in files. The store remembers the id of
/// every entity it loaded and gives new ids to entities created afterwards, so saving the same
/// world twice produces the same ids in the same order.
/// </para>
/// <para>
/// Unknown components (a module is not installed) are kept per scene id and written back on save,
/// because the design requires that a scene does not silently lose information. Once the module is
/// back, the same bytes are loaded as a real component.
/// </para>
/// </remarks>
public sealed class SceneStore
{
    private readonly Dictionary<Entity, int> _ids = [];
    private readonly List<SceneUnknownComponent> _unknown = [];

    /// <summary>Number of entities with a known scene id.</summary>
    public int KnownEntities => _ids.Count;

    /// <summary>Number of raw components kept for types this build does not know.</summary>
    public int UnknownComponents => _unknown.Count;

    /// <summary>Loads a scene and remembers its identity.</summary>
    /// <param name="stream">Source stream; left open.</param>
    /// <param name="world">World to fill.</param>
    public SceneReadResult Load(Stream stream, World world)
    {
        var result = SceneReader.Read(stream, world);

        foreach (var pair in result.Report.SceneIds)
        {
            _ids[pair.Key] = pair.Value;
        }

        _unknown.AddRange(result.Report.Unknown);
        return result;
    }

    /// <summary>Saves the world, keeping loaded ids and unknown components.</summary>
    /// <param name="world">World to save.</param>
    /// <param name="stream">Destination stream; left open.</param>
    public void Save(World world, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(stream);

        foreach (var entity in _ids.Keys.Where(entity => !world.IsAlive(entity)).ToArray())
        {
            var sceneId = _ids[entity];
            _ids.Remove(entity);
            _unknown.RemoveAll(component => component.SceneId == sceneId);
        }

        SceneWriter.Write(world, stream, _ids, _unknown, _ids);
    }
}
