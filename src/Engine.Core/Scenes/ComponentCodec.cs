using System.Reflection;
using System.Runtime.InteropServices;
using OpenEngine.Core.ECS;

namespace OpenEngine.Core.Scenes;

/// <summary>
/// Turns raw component bytes into a component on an entity, without boxing a value per entity.
/// </summary>
/// <remarks>
/// One delegate is compiled per registered type when the scene reader first meets it. Reflection
/// happens once per type, not once per entity, which keeps a 10k-entity load in the same order of
/// magnitude as the save.
/// </remarks>
internal static class ComponentCodec
{
    private delegate void Loader(World world, Entity entity, ReadOnlySpan<byte> bytes);

    private static readonly Dictionary<int, Loader> Loaders = [];
    private static readonly MethodInfo GenericLoad = typeof(ComponentCodec)
        .GetMethod(nameof(LoadGeneric), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>Adds the component described by raw bytes to the entity.</summary>
    public static void Load(int id, World world, Entity entity, ReadOnlySpan<byte> bytes)
    {
        if (!Loaders.TryGetValue(id, out var loader))
        {
            var info = ComponentRegistry.GetInfo(id)
                ?? throw new SceneFormatException($"Component id {id} is not registered.");
            var method = GenericLoad.MakeGenericMethod(info.Type);
            loader = (Loader)method.CreateDelegate(typeof(Loader));
            Loaders.Add(id, loader);
        }

        loader(world, entity, bytes);
    }

    /// <summary>Interprets raw bytes as a boxed value, used by the JSON exporter.</summary>
    public static object? ToObject(Type type, ReadOnlySpan<byte> bytes)
    {
        var buffer = bytes.ToArray();
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            return Marshal.PtrToStructure(handle.AddrOfPinnedObject(), type);
        }
        finally
        {
            handle.Free();
        }
    }

    private static void LoadGeneric<T>(World world, Entity entity, ReadOnlySpan<byte> bytes)
        where T : unmanaged => world.Add(entity, MemoryMarshal.Read<T>(bytes));
}
