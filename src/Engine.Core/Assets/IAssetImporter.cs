using System.Text;

namespace OpenEngine.Core.Assets;

/// <summary>
/// Turns one source file into a runtime artifact in the library cache. Importers are plain code
/// in the engine — the pipeline is core, not a module extension point (ADR-08).
/// </summary>
public interface IAssetImporter
{
    /// <summary>The importer name stored in `.meta` files; each source names its importer.</summary>
    string Type { get; }

    /// <summary>Reads the source and writes the artifact; the stream is closed by the caller.</summary>
    /// <param name="sourcePath">Absolute path of the source file.</param>
    /// <param name="output">Fresh stream positioned at zero.</param>
    void Import(string sourcePath, Stream output);
}

/// <summary>Imports uncompressed 24/32-bit BMP files as texture artifacts.</summary>
public sealed class TextureBmpImporter : IAssetImporter
{
    /// <inheritdoc />
    public string Type => "texture";

    /// <inheritdoc />
    public void Import(string sourcePath, Stream output)
    {
        var pixels = BmpImage.Decode(File.ReadAllBytes(sourcePath), out var width, out var height);
        using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        writer.Write("OIMP"u8);
        writer.Write(1);
        writer.Write(width);
        writer.Write(height);
        writer.Write(pixels);
    }
}
