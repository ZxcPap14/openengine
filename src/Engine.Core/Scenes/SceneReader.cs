using System.Text;
using OpenEngine.Core.ECS;

namespace OpenEngine.Core.Scenes;

/// <summary>Reads the binary scene format and rebuilds entities in a world.</summary>
public static class SceneReader
{
    /// <summary>Reads a scene into the world.</summary>
    /// <param name="stream">Source stream; left open.</param>
    /// <param name="world">World to fill; it may already contain entities.</param>
    /// <returns>The load report plus the scene-id to entity mapping.</returns>
    public static SceneReadResult Read(Stream stream, World world)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(world);

        var prepared = SceneMigration.Upgrade(stream);
        try
        {
            return ReadCurrent(prepared, world);
        }
        finally
        {
            if (!ReferenceEquals(prepared, stream))
            {
                prepared.Dispose();
            }
        }
    }

    private static SceneReadResult ReadCurrent(Stream stream, World world)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);

        var magic = reader.ReadBytes(SceneFormat.Magic.Length);
        if (magic.Length != SceneFormat.Magic.Length || !magic.AsSpan().SequenceEqual(SceneFormat.Magic))
        {
            throw new SceneFormatException("Stream is not a scene: bad signature.");
        }

        var version = reader.ReadInt32();
        if (version != SceneFormat.CurrentVersion)
        {
            throw new SceneFormatException(
                $"Scene version {version} survived migration; this build expects {SceneFormat.CurrentVersion}.");
        }

        var typeCount = reader.ReadInt32();
        if (typeCount < 0 || typeCount > ComponentRegistry.MaxComponents)
        {
            throw new SceneFormatException($"Type table size {typeCount} is out of range.");
        }

        var declared = new Dictionary<int, (int Size, ulong Hash, string Name)>(typeCount);
        for (var i = 0; i < typeCount; i++)
        {
            var id = reader.ReadInt32();
            var size = reader.ReadInt32();
            var layoutHash = reader.ReadUInt64();
            var name = reader.ReadString();

            var info = ComponentRegistry.GetInfo(id);
            if (info is not null && (info.Size != size || info.LayoutHash != layoutHash))
            {
                throw new SceneFormatException(
                    $"Component {name} (id {id}) changed layout: file has size {size} hash {layoutHash:x}, " +
                    $"this build has size {info.Size} hash {info.LayoutHash:x}.");
            }

            declared[id] = (size, layoutHash, name);
        }

        var entityCount = reader.ReadInt32();
        if (entityCount < 0)
        {
            throw new SceneFormatException($"Entity count {entityCount} is negative.");
        }

        var entities = new Dictionary<int, Entity>(entityCount);
        var sceneIds = new Dictionary<Entity, int>(entityCount);
        var names = new Dictionary<int, string>(entityCount);
        var parentSceneIds = new Dictionary<int, int>(entityCount);
        var skipped = new SortedSet<int>();
        var unknown = new List<SceneUnknownComponent>();
        var buffer = new byte[SceneFormat.MaxComponentSize];
        var componentCount = 0;

        for (var i = 0; i < entityCount; i++)
        {
            var sceneId = reader.ReadInt32();
            if (sceneId <= 0)
            {
                throw new SceneFormatException($"Entity {i} has invalid scene id {sceneId}.");
            }

            if (entities.ContainsKey(sceneId))
            {
                throw new SceneFormatException($"Scene id {sceneId} appears twice.");
            }

            var name = reader.ReadString();
            var parentSceneId = reader.ReadInt32();
            if (parentSceneId < 0)
            {
                throw new SceneFormatException($"Entity {i} has parent scene id {parentSceneId}; parents are 0 or a scene id.");
            }

            var entity = world.Create();
            entities[sceneId] = entity;
            sceneIds[entity] = sceneId;
            names[sceneId] = name;
            parentSceneIds[sceneId] = parentSceneId;

            var components = reader.ReadInt32();
            if (components < 0 || components > ComponentRegistry.MaxComponents + 1)
            {
                throw new SceneFormatException($"Entity {i} declares {components} components.");
            }

            for (var c = 0; c < components; c++)
            {
                var id = reader.ReadInt32();
                var size = reader.ReadInt32();
                if (size < 0 || size > SceneFormat.MaxComponentSize)
                {
                    throw new SceneFormatException($"Component {id} has size {size}; the limit is {SceneFormat.MaxComponentSize}.");
                }

                var read = reader.Read(buffer, 0, size);
                if (read != size)
                {
                    throw new SceneFormatException($"Scene ended inside component {id} of entity {i}.");
                }

                var info = ComponentRegistry.GetInfo(id);
                if (info is null)
                {
                    skipped.Add(id);
                    unknown.Add(new SceneUnknownComponent(sceneId, id, buffer.AsSpan(0, size).ToArray()));
                    continue;
                }

                if (info.Size != size)
                {
                    throw new SceneFormatException(
                        $"Component {info.Name} (id {id}) has size {size} in the file, this build expects {info.Size}.");
                }

                ComponentCodec.Load(id, world, entity, buffer.AsSpan(0, size));
                componentCount++;
            }
        }

        ValidateParents(parentSceneIds, entityCount);

        _ = declared;
        var report = new SceneLoadReport(entityCount, componentCount, [.. skipped], sceneIds, unknown, names, parentSceneIds);
        return new SceneReadResult(report, entities);
    }

    /// <summary>
    /// Parents must be 0 (root) or an existing scene id, never the entity itself, and the chains
    /// must be acyclic; a corrupt file must fail here instead of producing a broken hierarchy.
    /// </summary>
    private static void ValidateParents(Dictionary<int, int> parentSceneIds, int entityCount)
    {
        foreach (var pair in parentSceneIds)
        {
            if (pair.Value == 0)
            {
                continue;
            }

            if (pair.Value == pair.Key)
            {
                throw new SceneFormatException($"Scene id {pair.Key} is its own parent.");
            }

            if (!parentSceneIds.ContainsKey(pair.Value))
            {
                throw new SceneFormatException(
                    $"Scene id {pair.Key} has parent {pair.Value}, which the scene does not contain.");
            }
        }

        foreach (var pair in parentSceneIds)
        {
            var steps = 0;
            var current = pair.Key;
            while (parentSceneIds.TryGetValue(current, out var parent) && parent != 0)
            {
                current = parent;
                steps++;
                if (steps > entityCount)
                {
                    throw new SceneFormatException($"Scene id {pair.Key} is part of a parent cycle.");
                }
            }
        }
    }
}
