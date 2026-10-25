using System.Reflection;
using System.Runtime.CompilerServices;
using OpenEngine.Core.ECS;

namespace OpenEngine.Editor.Document;

/// <summary>
/// Moves component values between an ECS world and raw bytes without knowing the types at compile
/// time: one delegate per registered component type, compiled on first use.
/// </summary>
/// <remarks>
/// The scene format carries bytes, the document stores bytes, so only the world boundary needs
/// typed access. Reflection happens once per component type — the same trade the scene reader's
/// codec makes — never once per entity.
/// </remarks>
internal static class ComponentAccess
{
    private delegate void Adder(World world, Entity entity, byte[] bytes);
    private delegate byte[]? Reader(World world, Entity entity);

    private static readonly Dictionary<int, Adder> Adders = [];
    private static readonly Dictionary<int, Reader> Readers = [];
    private static readonly MethodInfo GenericAdd = typeof(ComponentAccess)
        .GetMethod(nameof(AddGeneric), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo GenericRead = typeof(ComponentAccess)
        .GetMethod(nameof(ReadGeneric), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>Adds the component described by raw bytes to the entity in the world.</summary>
    public static void Add(World world, Entity entity, int componentId, byte[] bytes)
    {
        if (!Adders.TryGetValue(componentId, out var adder))
        {
            var info = ComponentRegistry.GetInfo(componentId)
                ?? throw new InvalidOperationException($"Component id {componentId} is not registered.");
            adder = GenericAdd.MakeGenericMethod(info.Type).CreateDelegate<Adder>();
            Adders[componentId] = adder;
        }

        adder(world, entity, bytes);
    }

    /// <summary>Reads the entity's component as raw bytes; null when the entity lacks it.</summary>
    public static byte[]? Read(World world, Entity entity, int componentId)
    {
        if (!Readers.TryGetValue(componentId, out var reader))
        {
            var info = ComponentRegistry.GetInfo(componentId)
                ?? throw new InvalidOperationException($"Component id {componentId} is not registered.");
            reader = GenericRead.MakeGenericMethod(info.Type).CreateDelegate<Reader>();
            Readers[componentId] = reader;
        }

        return reader(world, entity);
    }

    private static void AddGeneric<T>(World world, Entity entity, byte[] bytes) where T : unmanaged =>
        world.Add(entity, Unsafe.As<byte, T>(ref bytes[0]));

    private static byte[]? ReadGeneric<T>(World world, Entity entity) where T : unmanaged
    {
        if (!world.Has<T>(entity))
        {
            return null;
        }

        var bytes = new byte[Unsafe.SizeOf<T>()];
        Unsafe.As<byte, T>(ref bytes[0]) = world.Get<T>(entity);
        return bytes;
    }
}
