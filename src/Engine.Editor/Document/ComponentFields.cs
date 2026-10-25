using OpenEngine.Core.ECS;

namespace OpenEngine.Editor.Document;

/// <summary>What kind of value one component field carries.</summary>
public enum FieldKind : byte
{
    /// <summary>A 32-bit IEEE float; inspector edits go through <see langword="float.Parse"/>.</summary>
    Scalar,

    /// <summary>A 32-bit signed integer.</summary>
    Number,

    /// <summary>The inspector does not edit this field (bools, vectors, enums, nested data).</summary>
    Unsupported,
}

/// <summary>One editable field of a component: name, byte offset in the component layout, kind and current value.</summary>
public readonly record struct ComponentField(string Name, int Offset, FieldKind Kind, double Value);

/// <summary>
/// Lists the fields of a component's bytes and applies single-field edits, so the inspector works
/// on raw component data without knowing the types.
/// </summary>
/// <remarks>
/// Offsets are accumulated over declaration order for the plain blittable kinds (float, int,
/// uint, byte) — the layout the scene format already relies on. A field of any other kind is
/// reported as <see cref="FieldKind.Unsupported"/> and ends the walk: safely rendering structs
/// with nested layouts is profiler-backed work, not a guess. Reflection happens once per
/// component type, the same trade as <see cref="ComponentAccess"/>.
/// </remarks>
public static class ComponentFields
{
    private readonly record struct FieldInfo(string Name, int Offset, FieldKind Kind, int Size);

    private static readonly Dictionary<int, FieldInfo[]> Cache = [];

    /// <summary>The fields of the component described by <paramref name="bytes"/>.</summary>
    public static IReadOnlyList<ComponentField> Describe(int componentId, byte[] bytes)
    {
        var fields = FieldsOf(componentId);
        var result = new ComponentField[fields.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            ref var info = ref fields[i];
            result[i] = new ComponentField(
                info.Name,
                info.Offset,
                info.Kind,
                Read(bytes, info.Offset, info.Kind));
        }

        return result;
    }

    /// <summary>
    /// Returns a copy of the bytes with one field changed; everything else is untouched, which is
    /// exactly what a <c>SetComponentCommand</c> undo needs.
    /// </summary>
    public static byte[] Apply(int componentId, byte[] bytes, int fieldIndex, double value)
    {
        var fields = FieldsOf(componentId);
        if (fieldIndex < 0 || fieldIndex >= fields.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(fieldIndex));
        }

        ref var info = ref fields[fieldIndex];
        if (info.Kind == FieldKind.Unsupported)
        {
            throw new InvalidOperationException($"Field {info.Name} is not editable.");
        }

        var copy = (byte[])bytes.Clone();
        Write(copy, info.Offset, info.Kind, value);
        return copy;
    }

    private static FieldInfo[] FieldsOf(int componentId)
    {
        if (Cache.TryGetValue(componentId, out var cached))
        {
            return cached;
        }

        var info = ComponentRegistry.GetInfo(componentId)
            ?? throw new InvalidOperationException($"Component id {componentId} is not registered.");
        var fields = DescribeType(info.Type);
        Cache[componentId] = fields;
        return fields;
    }

    private static FieldInfo[] DescribeType(Type type)
    {
        var fields = new List<FieldInfo>();
        var offset = 0;
        foreach (var field in type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            var kind = Kind(field.FieldType);
            if (kind == FieldKind.Unsupported)
            {
                fields.Add(new FieldInfo(field.Name, offset, FieldKind.Unsupported, 0));
                break;
            }

            var size = field.FieldType == typeof(float) || field.FieldType == typeof(int) || field.FieldType == typeof(uint) ? 4 : 1;
            fields.Add(new FieldInfo(field.Name, offset, kind, size));
            offset += size;
        }

        return [.. fields];
    }

    private static FieldKind Kind(Type type) => type == typeof(float)
        ? FieldKind.Scalar
        : type == typeof(int) || type == typeof(uint)
            ? FieldKind.Number
            : FieldKind.Unsupported;

    private static double Read(byte[] bytes, int offset, FieldKind kind) => kind switch
    {
        FieldKind.Scalar => BitConverter.Int32BitsToSingle(BitConverter.ToInt32(bytes, offset)),
        FieldKind.Number => BitConverter.ToInt32(bytes, offset),
        _ => 0,
    };

    private static void Write(byte[] bytes, int offset, FieldKind kind, double value)
    {
        switch (kind)
        {
            case FieldKind.Scalar:
                BitConverter.TryWriteBytes(bytes.AsSpan(offset), (float)value);
                break;
            case FieldKind.Number:
                BitConverter.TryWriteBytes(bytes.AsSpan(offset), (int)value);
                break;
        }
    }
}
