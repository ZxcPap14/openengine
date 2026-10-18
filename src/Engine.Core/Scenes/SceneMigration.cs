using System.Text;

namespace OpenEngine.Core.Scenes;

/// <summary>
/// Upgrades old scene streams to <see cref="SceneFormat.CurrentVersion"/> before the reader parses
/// them.
/// </summary>
/// <remarks>
/// Each step reads one version and writes the next, so a v1 file goes through v2 even if the
/// current version later becomes v5. Upgrading is done on bytes, not on a world: a migration must
/// not depend on which components happen to be registered in this build, otherwise the same file
/// would migrate differently in two processes.
/// </remarks>
public static class SceneMigration
{
    /// <summary>Returns a stream positioned at the start of a current-version scene.</summary>
    /// <param name="stream">Input stream; left open.</param>
    /// <returns>The same stream when it is already current, otherwise an upgraded copy.</returns>
    public static Stream Upgrade(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        long start = stream.CanSeek ? stream.Position : 0;
        using (var probe = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true))
        {
            var magic = probe.ReadBytes(SceneFormat.Magic.Length);
            if (magic.Length != SceneFormat.Magic.Length || !magic.AsSpan().SequenceEqual(SceneFormat.Magic))
            {
                throw new SceneFormatException("Stream is not a scene: bad signature.");
            }

            var version = probe.ReadInt32();
            if (version == SceneFormat.CurrentVersion)
            {
                if (stream.CanSeek)
                {
                    stream.Position = start;
                }

                return stream;
            }

            if (version < SceneFormat.OldestVersion || version > SceneFormat.CurrentVersion)
            {
                throw new SceneFormatException(
                    $"Scene version {version} cannot be read; this build reads versions " +
                    $"{SceneFormat.OldestVersion}..{SceneFormat.CurrentVersion}.");
            }

            stream.Position = start;
            return version switch
            {
                1 => UpgradeV1ToV2(stream),
                _ => throw new SceneFormatException($"No migration from version {version}."),
            };
        }
    }

    private static MemoryStream UpgradeV1ToV2(Stream input)
    {
        using var reader = new BinaryReader(input, Encoding.UTF8, leaveOpen: true);
        var output = new MemoryStream();
        using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);

        writer.Write(reader.ReadBytes(SceneFormat.Magic.Length));
        var sourceVersion = reader.ReadInt32();
        if (sourceVersion != 1)
        {
            throw new SceneFormatException($"Migration from version 1 got version {sourceVersion}.");
        }

        writer.Write(SceneFormat.CurrentVersion);

        // Type table is identical in both versions: version 2 only adds an id per entity.
        var typeCount = reader.ReadInt32();
        writer.Write(typeCount);
        for (var i = 0; i < typeCount; i++)
        {
            writer.Write(reader.ReadInt32());   // id
            writer.Write(reader.ReadInt32());   // size
            writer.Write(reader.ReadUInt64());  // layout hash
            writer.Write(reader.ReadString());  // name
        }

        var entityCount = reader.ReadInt32();
        if (entityCount < 0)
        {
            throw new SceneFormatException($"Entity count {entityCount} is negative.");
        }

        writer.Write(entityCount);
        for (var i = 0; i < entityCount; i++)
        {
            var entityId = i + 1;
            writer.Write(entityId);

            var components = reader.ReadInt32();
            if (components < 0)
            {
                throw new SceneFormatException($"Entity {i} declares {components} components.");
            }

            writer.Write(components);
            for (var c = 0; c < components; c++)
            {
                var id = reader.ReadInt32();
                var size = reader.ReadInt32();
                if (size < 0 || size > SceneFormat.MaxComponentSize)
                {
                    throw new SceneFormatException($"Component {id} has size {size}; the limit is {SceneFormat.MaxComponentSize}.");
                }

                var data = reader.ReadBytes(size);
                if (data.Length != size)
                {
                    throw new SceneFormatException($"Scene ended inside component {id} of entity {i}.");
                }

                writer.Write(id);
                writer.Write(size);
                writer.Write(data);
            }
        }

        output.Position = 0;
        return output;
    }
}
