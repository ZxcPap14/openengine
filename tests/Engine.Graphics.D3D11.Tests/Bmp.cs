using System.Buffers.Binary;

namespace OpenEngine.Graphics.D3D11.Tests;

/// <summary>
/// Minimal 32-bit BMP writer/reader. BMP keeps the golden baseline inspectable without
/// pulling an image codec dependency into the repository.
/// </summary>
internal static class Bmp
{
    private const int HeaderSize = 14 + 40;

    public static byte[] Write(ReadOnlySpan<byte> rgba, int width, int height)
    {
        var stride = width * 4;
        var fileSize = HeaderSize + (stride * height);
        var bytes = new byte[fileSize];

        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(2), fileSize);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(10), HeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), height);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(28), 32);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(34), stride * height);

        for (var y = 0; y < height; y++)
        {
            var sourceRow = (height - 1 - y) * stride;
            var targetRow = HeaderSize + (y * stride);

            for (var x = 0; x < width; x++)
            {
                var source = sourceRow + (x * 4);
                var target = targetRow + (x * 4);

                bytes[target + 0] = rgba[source + 2];
                bytes[target + 1] = rgba[source + 1];
                bytes[target + 2] = rgba[source + 0];
                bytes[target + 3] = rgba[source + 3];
            }
        }

        return bytes;
    }

    public static byte[] Read(byte[] bmp, out int width, out int height)
    {
        if (bmp.Length < HeaderSize || bmp[0] != 'B' || bmp[1] != 'M')
        {
            throw new InvalidDataException("Not a BMP file.");
        }

        var offset = BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(10));
        width = BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(18));
        height = BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(22));
        var stride = width * 4;
        var rgba = new byte[stride * height];

        for (var y = 0; y < height; y++)
        {
            var sourceRow = offset + ((height - 1 - y) * stride);
            var targetRow = y * stride;

            for (var x = 0; x < width; x++)
            {
                var source = sourceRow + (x * 4);
                var target = targetRow + (x * 4);

                rgba[target + 0] = bmp[source + 2];
                rgba[target + 1] = bmp[source + 1];
                rgba[target + 2] = bmp[source + 0];
                rgba[target + 3] = bmp[source + 3];
            }
        }

        return rgba;
    }
}
