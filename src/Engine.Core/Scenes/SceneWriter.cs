using System.Text;
using OpenEngine.Core.ECS;

namespace OpenEngine.Core.Scenes;

/// <summary>
/// Writes a world to the binary scene format: header, type table, then entities and their
/// component bytes.
/// </summary>
/// <remarks>
/// <para>
/// The type table carries the id, the size and the layout hash of every component, so a scene
/// written by a build with a different component layout is rejected with a clear error instead of
/// being read as garbage. Component order inside an entity follows the archetype, which is sorted
/// by id and therefore stable.
/// </para>
/// <para>
/// Every entity gets a stable scene id. A <see cref="SceneStore"/> keeps the ids of loaded
/// entities, so saving the same world twice produces the same ids and references between entities
/// can survive a save/load cycle.
/// </para>
/// <para>
/// The file ends with the dependency table: every non-empty <see cref="Assets.AssetRef"/> found in
/// the written components, sorted and deduplicated. It is collected while writing, which is why
/// the table sits after the entities.
/// </para>
/// </remarks>
public static class SceneWriter
{
    /// <summary>Writes the world with freshly assigned scene ids.</summary>
    /// <param name="world">World to save.</param>
    /// <param name="stream">Destination stream; left open.</param>
    public static void Write(World world, Stream stream) => Write(world, stream, null, null);

    /// <summary>Writes the world, preserving known scene ids and unknown component bytes.</summary>
    /// <param name="world">World to save.</param>
    /// <param name="stream">Destination stream; left open.</param>
    /// <param name="sceneIds">Known scene id per entity; entities missing here get new ids.</param>
    /// <param name="extras">Raw components to write back, each tagged with its scene id.</param>
    /// <param name="assignedOutput">When given, receives the id used for every entity written.</param>
    /// <param name="names">
    /// Entity name per world entity; entities missing here are written unnamed. Editor metadata:
    /// the runtime itself never reads names.
    /// </param>
    /// <param name="parentSceneIds">
    /// Scene id of the parent entity; missing or unmapped entities are written as roots. The id
    /// must belong to an entity in this scene; the reader rejects anything else.
    /// </param>
    public static void Write(
        World world,
        Stream stream,
        IReadOnlyDictionary<Entity, int>? sceneIds,
        IReadOnlyList<SceneUnknownComponent>? extras,
        IDictionary<Entity, int>? assignedOutput = null,
        IReadOnlyDictionary<Entity, string>? names = null,
        IReadOnlyDictionary<Entity, int>? parentSceneIds = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(stream);

        var extrasById = BuildExtrasLookup(extras);

        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(SceneFormat.Magic);
        writer.Write(SceneFormat.CurrentVersion);

        var ids = CollectComponentIds(world);
        writer.Write(ids.Count);
        foreach (var id in ids)
        {
            var info = ComponentRegistry.GetInfo(id)
                ?? throw new SceneFormatException($"Component id {id} is used by the world but not registered.");
            writer.Write(info.Id);
            writer.Write(info.Size);
            writer.Write(info.LayoutHash);
            writer.Write(info.Name);
        }

        writer.Write(world.Count);

        var assigned = new Dictionary<Entity, int>();
        var used = new HashSet<int>();
        if (sceneIds is not null)
        {
            foreach (var pair in sceneIds)
            {
                if (world.IsAlive(pair.Key) && used.Add(pair.Value))
                {
                    assigned.Add(pair.Key, pair.Value);
                }
            }
        }

        var nextId = 1;
        var buffer = new byte[SceneFormat.MaxComponentSize];
        var assets = new SortedSet<Guid>();

        foreach (var archetype in world.Archetypes)
        {
            foreach (var chunk in archetype.Chunks)
            {
                for (var row = 0; row < chunk.Count; row++)
                {
                    var entity = chunk.EntityAt(row);
                    if (!assigned.TryGetValue(entity, out var sceneId))
                    {
                        while (used.Contains(nextId))
                        {
                            nextId++;
                        }

                        sceneId = nextId++;
                        used.Add(sceneId);
                        assigned.Add(entity, sceneId);
                    }

                    var extra = extrasById is not null && extrasById.TryGetValue(sceneId, out var list) ? list : [];
                    assignedOutput?.TryAdd(entity, sceneId);
                    writer.Write(sceneId);
                    writer.Write(names is not null && names.TryGetValue(entity, out var name) ? name : string.Empty);
                    writer.Write(
                        parentSceneIds is not null && parentSceneIds.TryGetValue(entity, out var parentSceneId)
                            ? parentSceneId
                            : 0);
                    writer.Write(archetype.ComponentIds.Length + extra.Count);

                    foreach (var id in archetype.ComponentIds)
                    {
                        var column = chunk.Column(id)
                            ?? throw new SceneFormatException($"Chunk is missing component {id}.");

                        if (column.Size > SceneFormat.MaxComponentSize)
                        {
                            throw new SceneFormatException(
                                $"Component {id} is {column.Size} bytes; the limit is {SceneFormat.MaxComponentSize}.");
                        }

                        writer.Write(id);
                        writer.Write(column.Size);
                        column.WriteBytes(row, buffer.AsSpan(0, column.Size));
                        SceneAssetRefs.Collect(id, buffer.AsSpan(0, column.Size), assets);
                        writer.Write(buffer, 0, column.Size);
                    }

                    foreach (var record in extra)
                    {
                        writer.Write(record.ComponentId);
                        writer.Write(record.Data.Length);
                        writer.Write(record.Data);
                    }
                }
            }
        }

        writer.Write(assets.Count);
        foreach (var asset in assets)
        {
            writer.Write(asset.ToByteArray());
        }
    }

    private static Dictionary<int, List<SceneUnknownComponent>>? BuildExtrasLookup(
        IReadOnlyList<SceneUnknownComponent>? extras)
    {
        if (extras is null || extras.Count == 0)
        {
            return null;
        }

        var lookup = new Dictionary<int, List<SceneUnknownComponent>>();
        foreach (var record in extras)
        {
            if (!lookup.TryGetValue(record.SceneId, out var list))
            {
                list = [];
                lookup.Add(record.SceneId, list);
            }

            list.Add(record);
        }

        return lookup;
    }

    private static SortedSet<int> CollectComponentIds(World world)
    {
        var ids = new SortedSet<int>();
        foreach (var archetype in world.Archetypes)
        {
            foreach (var id in archetype.ComponentIds)
            {
                ids.Add(id);
            }
        }

        return ids;
    }
}
