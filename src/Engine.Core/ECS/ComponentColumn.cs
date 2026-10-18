using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace OpenEngine.Core.ECS;

/// <summary>Untyped view of one component column, used when an entity moves between archetypes.</summary>
internal interface IComponentColumn
{
    /// <summary>Component id this column stores.</summary>
    int ComponentId { get; }

    /// <summary>Size of one value in bytes.</summary>
    int Size { get; }

    /// <summary>Copies one value between columns of the same component type.</summary>
    void Copy(int sourceIndex, IComponentColumn destination, int destinationIndex);

    /// <summary>Resets one slot so it does not keep references alive.</summary>
    void Clear(int index);

    /// <summary>Writes the raw bytes of one value, used by the scene writer.</summary>
    void WriteBytes(int index, Span<byte> destination);

    /// <summary>Reads the raw bytes of one value, used by the scene reader.</summary>
    void ReadBytes(int index, ReadOnlySpan<byte> source);
}

/// <summary>
/// Storage for one component type inside one chunk. Values are contiguous, so a query hands the
/// game a span over them instead of an object per entity.
/// </summary>
/// <typeparam name="T">Unmanaged component type.</typeparam>
internal sealed class ComponentColumn<T> : IComponentColumn
    where T : unmanaged
{
    private readonly T[] _values;

    public ComponentColumn(int componentId, int capacity)
    {
        ComponentId = componentId;
        _values = new T[capacity];
    }

    /// <inheritdoc />
    public int ComponentId { get; }

    /// <inheritdoc />
    public int Size => Unsafe.SizeOf<T>();

    /// <summary>Values of this chunk, trimmed to the live row count by the caller.</summary>
    public Span<T> Values(int count) => _values.AsSpan(0, count);

    /// <summary>Writable reference to one value.</summary>
    public ref T At(int index) => ref _values[index];

    /// <inheritdoc />
    public void Copy(int sourceIndex, IComponentColumn destination, int destinationIndex) =>
        ((ComponentColumn<T>)destination)._values[destinationIndex] = _values[sourceIndex];

    /// <inheritdoc />
    public void Clear(int index) => _values[index] = default;

    /// <inheritdoc />
    public void WriteBytes(int index, Span<byte> destination)
    {
        var value = _values[index];
        MemoryMarshal.Write(destination, in value);
    }

    /// <inheritdoc />
    public void ReadBytes(int index, ReadOnlySpan<byte> source) => _values[index] = MemoryMarshal.Read<T>(source);
}
