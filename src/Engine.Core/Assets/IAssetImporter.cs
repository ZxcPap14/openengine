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

/// <summary>Imports uncompressed RIFF/WAVE files (16-bit PCM or 32-bit float, mono or stereo) as sound artifacts.</summary>
/// <remarks>The artifact is <c>OSND</c>, a version, the channel count, the sample rate, the interleaved
/// sample count and interleaved float PCM — exactly what <see cref="OpenEngine.Contracts.Audio.IAudioDevice.CreateSound"/> takes.</remarks>
public sealed class SoundWavImporter : IAssetImporter
{
    /// <inheritdoc />
    public string Type => "sound";

    /// <inheritdoc />
    public void Import(string sourcePath, Stream output)
    {
        var sound = WavSound.Decode(File.ReadAllBytes(sourcePath));
        using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        writer.Write("OSND"u8);
        writer.Write(1);
        writer.Write(sound.Channels);
        writer.Write(sound.SampleRate);
        writer.Write(sound.Samples.Length);
        foreach (var sample in sound.Samples)
        {
            writer.Write(sample);
        }
    }
}

/// <summary>Passes a source through verbatim: fonts and other data the game reads as-is.</summary>
public sealed class RawCopyImporter(string type) : IAssetImporter
{
    /// <inheritdoc />
    public string Type { get; } = type;

    /// <inheritdoc />
    public void Import(string sourcePath, Stream output)
    {
        using var source = File.OpenRead(sourcePath);
        source.CopyTo(output);
    }
}
