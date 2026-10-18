using System.Runtime.InteropServices;

namespace OpenEngine.Core.ECS;

/// <summary>Metadata for one registered component type.</summary>
/// <param name="Id">Stable numeric id used by archetypes and saved scenes.</param>
/// <param name="Type">CLR type of the component.</param>
/// <param name="Size">Size of one component in bytes.</param>
/// <param name="LayoutHash">Hash of the layout, checked when a scene is loaded.</param>
public sealed record ComponentTypeInfo(int Id, Type Type, int Size, ulong LayoutHash)
{
    /// <summary>Full name used in the scene type table, so a rename shows up as a mismatch.</summary>
    public string Name => Type.FullName ?? Type.Name;
}

/// <summary>
/// Maps component types to stable numeric ids.
/// </summary>
/// <remarks>
/// Ids are explicit, not derived from names: a saved scene must survive a rename, and a component
/// added by a module must not collide with an engine one. The registry is process-wide and
/// registration order is irrelevant, because ids are chosen by the caller.
/// </remarks>
public static class ComponentRegistry
{
    /// <summary>Component ids must stay below this, because archetypes are addressed by a 64-bit mask.</summary>
    public const int MaxComponents = 64;

    private static readonly object Gate = new();
    private static readonly Dictionary<Type, int> IdsByType = [];
    private static readonly ComponentTypeInfo?[] ById = new ComponentTypeInfo?[MaxComponents];
    private static int _next;

    /// <summary>Number of registered component types.</summary>
    public static int Count
    {
        get
        {
            lock (Gate)
            {
                return _next;
            }
        }
    }

    /// <summary>Registers a component type under an explicit id.</summary>
    /// <typeparam name="T">Component type; must be an unmanaged struct.</typeparam>
    /// <param name="id">Explicit id in <c>[0, 64)</c>.</param>
    /// <returns>The registered id.</returns>
    public static int Register<T>(int id)
        where T : unmanaged
    {
        if ((uint)id >= MaxComponents)
        {
            throw new ArgumentOutOfRangeException(nameof(id), id, $"Component ids must be in [0, {MaxComponents}).");
        }

        lock (Gate)
        {
            if (IdsByType.TryGetValue(typeof(T), out var existing))
            {
                if (existing != id)
                {
                    throw new InvalidOperationException(
                        $"{typeof(T).FullName} is already registered as {existing}, cannot register it as {id}.");
                }

                return existing;
            }

            if (ById[id] is { } taken)
            {
                throw new InvalidOperationException($"Component id {id} is already used by {taken.Name}.");
            }

            var info = CreateInfo(id, typeof(T));
            IdsByType[typeof(T)] = id;
            ById[id] = info;
            _next = System.Math.Max(_next, id + 1);
            return id;
        }
    }

    /// <summary>Returns the id of a component type, registering it under the next free id on first use.</summary>
    /// <remarks>Engine components should call <see cref="Register{T}(int)"/> so their ids never move.</remarks>
    public static int GetId<T>()
        where T : unmanaged
    {
        lock (Gate)
        {
            if (IdsByType.TryGetValue(typeof(T), out var existing))
            {
                return existing;
            }

            var id = FirstFreeId();
            if (id < 0)
            {
                throw new InvalidOperationException(
                    $"No component ids left: {MaxComponents} are registered. Register module components explicitly.");
            }

            var info = CreateInfo(id, typeof(T));
            IdsByType[typeof(T)] = id;
            ById[id] = info;
            _next = System.Math.Max(_next, id + 1);
            return id;
        }
    }

    /// <summary>Looks up the id of a component type without registering it.</summary>
    public static bool TryGetId<T>(out int id)
        where T : unmanaged
    {
        lock (Gate)
        {
            return IdsByType.TryGetValue(typeof(T), out id);
        }
    }

    /// <summary>Returns metadata for an id, or null when the id is unused.</summary>
    public static ComponentTypeInfo? GetInfo(int id)
    {
        if ((uint)id >= MaxComponents)
        {
            return null;
        }

        lock (Gate)
        {
            return ById[id];
        }
    }

    /// <summary>Clears the registry. Intended for tests that need a clean id space.</summary>
    public static void Reset()
    {
        lock (Gate)
        {
            IdsByType.Clear();
            Array.Clear(ById);
            _next = 0;
        }
    }

    private static int FirstFreeId()
    {
        for (var id = 0; id < MaxComponents; id++)
        {
            if (ById[id] is null)
            {
                return id;
            }
        }

        return -1;
    }

    private static ComponentTypeInfo CreateInfo(int id, Type type) =>
        new(id, type, SizeOf(type), LayoutHash(type));

    private static int SizeOf(Type type)
    {
        try
        {
            return Marshal.SizeOf(type);
        }
        catch (ArgumentException)
        {
            return 0;
        }
    }

    private static ulong LayoutHash(Type type)
    {
        // FNV-1a over the full name: deterministic across processes, unlike string.GetHashCode.
        var hash = 14695981039346656037UL;
        foreach (var c in type.FullName ?? type.Name)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }

        return hash;
    }
}
