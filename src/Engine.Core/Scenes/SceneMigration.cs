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

        var original = stream;
        long start = stream.CanSeek ? stream.Position : 0;
        int version;
        using (var probe = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true))
        {
            var magic = probe.ReadBytes(SceneFormat.Magic.Length);
            if (magic.Length != SceneFormat.Magic.Length || !magic.AsSpan().SequenceEqual(SceneFormat.Magic))
            {
                throw new SceneFormatException("Stream is not a scene: bad signature.");
            }

            version = probe.ReadInt32();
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
        }

        while (version != SceneFormat.CurrentVersion)
        {
            // Every step reads its input from the start; ReadVersion left it mid-stream.
            stream.Position = ReferenceEquals(stream, original) ? start : 0;
            var upgraded = version switch
            {
                1 => UpgradeV1ToV2(stream),
                2 => UpgradeV2ToV3(stream),
                3 => UpgradeV3ToV4(stream),
                _ => throw new SceneFormatException($"No migration from version {version}."),
            };

            if (!ReferenceEquals(stream, original))
            {
                stream.Dispose();
            }

            stream = upgraded;
            version = ReadVersion(stream);
        }

        // ReadVersion left the stream mid-header; the reader expects it at the start.
        stream.Position = 0;
        return stream;
    }

    private static int ReadVersion(Stream stream)
    {
        stream.Position = SceneFormat.Magic.Length;
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        return reader.ReadInt32();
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

        // The output is a version 2 scene, whatever the current version is: the next loop
        // iteration upgrades it further.
        writer.Write(2);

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

    private static MemoryStream UpgradeV2ToV3(Stream input)
    {
        using var reader = new BinaryReader(input, Encoding.UTF8, leaveOpen: true);
        var output = new MemoryStream();
        using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);

        writer.Write(reader.ReadBytes(SceneFormat.Magic.Length));
        var sourceVersion = reader.ReadInt32();
        if (sourceVersion != 2)
        {
            throw new SceneFormatException($"Migration from version 2 got version {sourceVersion}.");
        }

        writer.Write(3);

        // Type table is identical in both versions: version 3 only adds fields per entity.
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
            writer.Write(reader.ReadInt32());  // scene id
            writer.Write(string.Empty);        // v3 entity name; v2 had none
            writer.Write(0);                   // v3 parent scene id; v2 had none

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

    /// <summary>
    /// Version 4 appends the asset dependency table after the entities, so a version 3 body is
    /// already the version 4 body: the type table is copied and the rest is passed through, then
    /// an empty table is written. Old files had no <c>AssetRef</c> fields, so an empty table is
    /// the honest answer, not a guess.
    /// </summary>
    private static MemoryStream UpgradeV3ToV4(Stream input)
    {
        using var reader = new BinaryReader(input, Encoding.UTF8, leaveOpen: true);
        var output = new MemoryStream();
        using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);

        writer.Write(reader.ReadBytes(SceneFormat.Magic.Length));
        var sourceVersion = reader.ReadInt32();
        if (sourceVersion != 3)
        {
            throw new SceneFormatException($"Migration from version 3 got version {sourceVersion}.");
        }

        writer.Write(4);

        var typeCount = reader.ReadInt32();
        writer.Write(typeCount);
        for (var i = 0; i < typeCount; i++)
        {
            writer.Write(reader.ReadInt32());   // id
            writer.Write(reader.ReadInt32());   // size
            writer.Write(reader.ReadUInt64());  // layout hash
            writer.Write(reader.ReadString());  // name
        }

        reader.BaseStream.CopyTo(writer.BaseStream);
        writer.Write(0);

        output.Position = 0;
        return output;
    }
}
