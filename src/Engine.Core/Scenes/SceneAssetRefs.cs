using System.Reflection;
using System.Runtime.InteropServices;
using OpenEngine.Core.Assets;
using OpenEngine.Core.ECS;

namespace OpenEngine.Core.Scenes;

/// <summary>
/// Finds <see cref="AssetRef"/> fields in component bytes, so a saved scene lists the assets it
/// needs without the writer knowing any game's component types.
/// </summary>
/// <remarks>
/// The plan is computed once per component id: reflection is not run per entity. Only direct
/// public fields are collected; a reference nested inside another struct or in a fixed buffer is
/// not a dependency until a component actually needs that (shortcut: extend <see cref="Plan"/>
/// then, no format change is required — the table is just a list of GUIDs).
/// </remarks>
internal static class SceneAssetRefs
{
    /// <summary>Size of an <see cref="AssetRef"/> on disk: one GUID.</summary>
    public const int Size = 16;

    private static readonly Dictionary<int, int[]> OffsetsById = [];

    /// <summary>Adds every non-empty reference found in one component's bytes.</summary>
    /// <param name="componentId">Registered component id.</param>
    /// <param name="bytes">Exactly one component value.</param>
    /// <param name="into">Set that receives the asset GUIDs.</param>
    public static void Collect(int componentId, ReadOnlySpan<byte> bytes, ISet<Guid> into)
    {
        if (!OffsetsById.TryGetValue(componentId, out var offsets))
        {
            offsets = Plan(componentId);
            OffsetsById.Add(componentId, offsets);
        }

        foreach (var offset in offsets)
        {
            var id = MemoryMarshal.Read<Guid>(bytes.Slice(offset, Size));
            if (id != Guid.Empty)
            {
                into.Add(id);
            }
        }
    }

    private static int[] Plan(int componentId)
    {
        var info = ComponentRegistry.GetInfo(componentId);
        if (info is null)
        {
            return [];
        }

        var offsets = new List<int>();
        foreach (var field in info.Type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (field.FieldType == typeof(AssetRef))
            {
                offsets.Add((int)Marshal.OffsetOf(info.Type, field.Name));
            }
        }

        return [.. offsets];
    }
}
