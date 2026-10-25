using System.Buffers.Binary;
using System.Text;

namespace OpenEngine.Core.Assets;

/// <summary>
/// Minimal BMP reader: uncompressed 24- and 32-bit images, the same subset the golden-image
/// tests chose so the repository carries no codec dependency.
/// </summary>
/// <remarks>
/// BMP is the v1 texture format on purpose: PNG needs an inflate decoder or a package, and the
/// pipeline must work offline. Anything outside the subset (compression, palettes, 16-bit depth)
/// is rejected with a named error — a wrong import is worse than a clear failure.
/// </remarks>
public static class BmpImage
{
    private const int FileHeaderSize = 14;
    private const int InfoHeaderSize = 40;

    /// <summary>Decodes the image to row-major RGBA8, top row first.</summary>
    /// <param name="bytes">The whole BMP file.</param>
    /// <param name="width">Image width in pixels.</param>
    /// <param name="height">Image height in pixels.</param>
    public static byte[] Decode(ReadOnlySpan<byte> bytes, out int width, out int height)
    {
        if (bytes.Length < FileHeaderSize + InfoHeaderSize || bytes[0] != (byte)'B' || bytes[1] != (byte)'M')
        {
            throw new InvalidDataException("Not a BMP file.");
        }

        var pixelOffset = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(10));
        width = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(18));
        height = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(22));
        var planes = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(26));
        var bitsPerPixel = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(28));
        var compression = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(30));

        if (planes != 1)
        {
            throw new InvalidDataException($"BMP declares {planes} planes; only 1 is supported.");
        }

        if (compression != 0)
        {
            throw new InvalidDataException("Compressed BMP is not supported; save uncompressed 24- or 32-bit.");
        }

        if (bitsPerPixel is not (24 or 32))
        {
            throw new InvalidDataException($"BMP is {bitsPerPixel} bits per pixel; only 24 and 32 are supported.");
        }

        if (width <= 0 || height == 0)
        {
            throw new InvalidDataException($"BMP has an invalid size {width}x{height}.");
        }

        var topDown = height < 0;
        height = topDown ? -height : height;
        var bytesPerPixel = bitsPerPixel / 8;
        var stride = (width * bytesPerPixel + 3) & ~3;
        var required = pixelOffset + (stride * height);
        if (bytes.Length < required)
        {
            throw new InvalidDataException($"BMP is truncated: {bytes.Length} bytes present, {required} needed.");
        }

        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var sourceRow = topDown ? y : height - 1 - y;
            var source = pixelOffset + (sourceRow * stride);
            var target = y * width * 4;
            for (var x = 0; x < width; x++)
            {
                var s = source + (x * bytesPerPixel);
                var t = target + (x * 4);
                rgba[t] = bytes[s + 2];
                rgba[t + 1] = bytes[s + 1];
                rgba[t + 2] = bytes[s];
                rgba[t + 3] = bytesPerPixel == 4 ? bytes[s + 3] : byte.MaxValue;
            }
        }

        return rgba;
    }

    /// <summary>
    /// Encodes RGBA pixels as a 32-bit BMP; used by tests and tools to produce fixtures, not by
    /// the runtime.
    /// </summary>
    public static byte[] Encode(ReadOnlySpan<byte> rgba, int width, int height)
    {
        if (rgba.Length < width * height * 4)
        {
            throw new ArgumentException("Pixel data is smaller than the image.", nameof(rgba));
        }

        var stride = width * 4;
        var fileSize = FileHeaderSize + InfoHeaderSize + (stride * height);
        var bytes = new byte[fileSize];

        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(2), fileSize);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(10), FileHeaderSize + InfoHeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(14), InfoHeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), height);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(28), 32);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(34), stride * height);

        for (var y = 0; y < height; y++)
        {
            var sourceRow = (height - 1 - y) * stride;
            var targetRow = FileHeaderSize + InfoHeaderSize + (y * stride);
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
}
