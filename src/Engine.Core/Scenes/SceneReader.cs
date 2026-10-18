using System.Text;
using OpenEngine.Core.ECS;

namespace OpenEngine.Core.Scenes;

/// <summary>Reads the binary scene format and rebuilds entities in a world.</summary>
public static class SceneReader
{
    /// <summary>Reads a scene into the world.</summary>
    /// <param name="stream">Source stream; left open.</param>
    /// <param name="world">World to fill; it may already contain entities.</param>
    /// <returns>What the load produced, including components it had to skip.</returns>
    public static SceneLoadReport Read(Stream stream, World world)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(world);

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
                $"Scene version {version} cannot be read; this build writes version {SceneFormat.CurrentVersion}.");
        }

        var typeCount = reader.ReadInt32();
        if (typeCount < 0 || typeCount > ComponentRegistry.MaxComponents)
        {
            throw new SceneFormatException($"Type table size {typeCount} is out of range.");
        }

        var knownTypes = new Dictionary<int, int>(typeCount);
        for (var i = 0; i < typeCount; i++)
        {
            var id = reader.ReadInt32();
            var size = reader.ReadInt32();
            var layoutHash = reader.ReadUInt64();
            var name = reader.ReadString();

            var info = ComponentRegistry.GetInfo(id);
            if (info is null)
            {
                continue;
            }

            if (info.Size != size || info.LayoutHash != layoutHash)
            {
                throw new SceneFormatException(
                    $"Component {name} (id {id}) changed layout: file has size {size} hash {layoutHash:x}, " +
                    $"this build has size {info.Size} hash {info.LayoutHash:x}.");
            }

            knownTypes.Add(id, size);
        }

        var entityCount = reader.ReadInt32();
        if (entityCount < 0)
        {
            throw new SceneFormatException($"Entity count {entityCount} is negative.");
        }

        var skipped = new SortedSet<int>();
        var buffer = new byte[SceneFormat.MaxComponentSize];
        var componentCount = 0;

        for (var i = 0; i < entityCount; i++)
        {
            var entity = world.Create();
            var components = reader.ReadInt32();
            if (components < 0 || components > ComponentRegistry.MaxComponents)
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

                if (!knownTypes.ContainsKey(id))
                {
                    skipped.Add(id);
                    continue;
                }

                ComponentCodec.Load(id, world, entity, buffer.AsSpan(0, size));
                componentCount++;
            }
        }

        return new SceneLoadReport(entityCount, componentCount, [.. skipped]);
    }
}
