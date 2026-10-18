using System.Text;
using OpenEngine.Core.ECS;

namespace OpenEngine.Core.Scenes;

/// <summary>
/// Writes a world to the binary scene format: header, type table, then entities and their
/// component bytes.
/// </summary>
/// <remarks>
/// The type table carries the id, the size and the layout hash of every component, so a scene
/// written by a build with a different component layout is rejected with a clear error instead of
/// being read as garbage. Component order inside an entity follows the archetype, which is sorted
/// by id and therefore stable.
/// </remarks>
public static class SceneWriter
{
    /// <summary>Writes the world to a stream.</summary>
    /// <param name="world">World to save.</param>
    /// <param name="stream">Destination stream; left open.</param>
    public static void Write(World world, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(stream);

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

        Span<byte> buffer = stackalloc byte[SceneFormat.MaxComponentSize];
        foreach (var archetype in world.Archetypes)
        {
            foreach (var chunk in archetype.Chunks)
            {
                for (var row = 0; row < chunk.Count; row++)
                {
                    writer.Write(archetype.ComponentIds.Length);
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
                        column.WriteBytes(row, buffer[..column.Size]);
                        writer.Write(buffer[..column.Size]);
                    }
                }
            }
        }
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
