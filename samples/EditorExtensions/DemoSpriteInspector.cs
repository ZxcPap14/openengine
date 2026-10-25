using System.Buffers.Binary;
using System.Globalization;
using OpenEngine.Contracts.Editor;

namespace EditorExtensions;

/// <summary>
/// Custom inspector for the demo sprite component (id 63): float SizeX, float SizeY,
/// Guid TextureAsset — 24 bytes. The editor's generic field walk cannot edit a Guid; this
/// inspector can, which is exactly why custom inspectors exist.
/// </summary>
public sealed class DemoSpriteInspector : IComponentInspector
{
    private const int Size = 24;

    /// <inheritdoc />
    public int ComponentId => 63;

    /// <inheritdoc />
    public IReadOnlyList<EditorField> Describe(byte[] bytes)
    {
        if (bytes.Length != Size)
        {
            throw new ArgumentException($"DemoSprite is {bytes.Length} bytes; the layout needs {Size}.", nameof(bytes));
        }

        return
        [
            new EditorField("SizeX", ReadFloat(bytes, 0).ToString("R", CultureInfo.InvariantCulture), ReadOnly: false),
            new EditorField("SizeY", ReadFloat(bytes, 4).ToString("R", CultureInfo.InvariantCulture), ReadOnly: false),
            new EditorField("TextureAsset", new Guid(bytes.AsSpan(8, 16)).ToString(), ReadOnly: false),
        ];
    }

    /// <inheritdoc />
    public byte[]? Apply(byte[] bytes, int fieldIndex, string text)
    {
        if (bytes.Length != Size)
        {
            throw new ArgumentException($"DemoSprite is {bytes.Length} bytes; the layout needs {Size}.", nameof(bytes));
        }

        var edited = bytes.ToArray();
        return fieldIndex switch
        {
            0 => WithFloat(edited, 0, text),
            1 => WithFloat(edited, 4, text),
            2 => WithGuid(edited, text),
            _ => throw new ArgumentOutOfRangeException(nameof(fieldIndex), fieldIndex, "DemoSprite has three fields."),
        };
    }

    private static float ReadFloat(byte[] bytes, int offset) => BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(offset, 4));

    private static byte[]? WithFloat(byte[] edited, int offset, string text)
    {
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        BinaryPrimitives.WriteSingleLittleEndian(edited.AsSpan(offset, 4), value);
        return edited;
    }

    private static byte[]? WithGuid(byte[] edited, string text)
    {
        if (!Guid.TryParse(text, out var guid))
        {
            return null;
        }

        guid.ToByteArray().AsSpan(0, 16).CopyTo(edited.AsSpan(8, 16));
        return edited;
    }
}
