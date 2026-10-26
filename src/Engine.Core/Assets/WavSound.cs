using System.Buffers.Binary;

namespace OpenEngine.Core.Assets;

/// <summary>Decoded PCM sound: interleaved float samples in [-1, 1], one or two channels.</summary>
/// <param name="Channels">1 for mono, 2 for stereo.</param>
/// <param name="SampleRate">Samples per second per channel.</param>
/// <param name="Samples">Interleaved float PCM; length is frames × channels.</param>
public sealed record WavSound(int Channels, int SampleRate, float[] Samples)
{
    /// <summary>Smallest parseable RIFF payload: "RIFF" + size + "WAVE" + a 24-byte fmt chunk.</summary>
    private const int MinHeaderBytes = 12 + 24;

    /// <summary>
    /// Decodes an uncompressed RIFF/WAVE file: 16-bit integer or 32-bit IEEE float PCM, mono or
    /// stereo. Compressed and exotic layouts fail with a clear message — the engine imports what
    /// it can fully explain, like the BMP decoder.
    /// </summary>
    public static WavSound Decode(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length < MinHeaderBytes
            || bytes[0] != (byte)'R' || bytes[1] != (byte)'I' || bytes[2] != (byte)'F' || bytes[3] != (byte)'F'
            || bytes[8] != (byte)'W' || bytes[9] != (byte)'A' || bytes[10] != (byte)'V' || bytes[11] != (byte)'E')
        {
            throw new InvalidDataException("Sound is not a RIFF/WAVE file.");
        }

        var riffSize = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4));
        if (riffSize > 0 && 8L + riffSize > bytes.Length)
        {
            throw new InvalidDataException($"WAV declares {riffSize} bytes of payload but the file is {bytes.Length}.");
        }

        var channels = 0;
        var sampleRate = 0;
        var bits = 0;
        var format = 0;
        var dataStart = -1;
        var dataLength = 0;
        var position = 12;
        while (position + 8 <= bytes.Length)
        {
            var id = bytes.AsSpan(position, 4);
            var size = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(position + 4));
            var body = position + 8;
            if (size < 0 || body + size > bytes.Length)
            {
                throw new InvalidDataException($"WAV chunk at {position} declares {size} bytes and runs past the file.");
            }

            if (id is [(byte)'f', (byte)'m', (byte)'t', (byte)' '] && size >= 16)
            {
                format = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(body));
                channels = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(body + 2));
                sampleRate = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(body + 4));
                bits = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(body + 14));
            }
            else if (id is [(byte)'d', (byte)'a', (byte)'t', (byte)'a'])
            {
                dataStart = body;
                dataLength = size;
            }

            position = body + size + (size & 1);
        }

        if (channels is not (1 or 2))
        {
            throw new InvalidDataException($"WAV has {channels} channels; the mixer takes mono or stereo.");
        }

        if (sampleRate <= 0)
        {
            throw new InvalidDataException("WAV has no fmt chunk with a positive sample rate.");
        }

        if (dataStart < 0)
        {
            throw new InvalidDataException("WAV has no data chunk.");
        }

        var bytesPerSample = bits switch
        {
            16 => 2,
            32 => 4,
            _ => throw new InvalidDataException($"WAV uses {bits}-bit samples; the importer reads 16-bit PCM and 32-bit float."),
        };
        if (format is not (1 or 3))
        {
            throw new InvalidDataException($"WAV format tag {format} is compressed; the importer reads PCM (1) and IEEE float (3).");
        }

        if (format == 3 && bits != 32)
        {
            throw new InvalidDataException($"WAV is float with {bits} bits; the importer reads 32-bit float only.");
        }

        var frameBytes = channels * bytesPerSample;
        var frames = dataLength / frameBytes;
        if (frames <= 0)
        {
            throw new InvalidDataException("WAV data chunk holds no complete frames.");
        }

        var samples = new float[frames * channels];
        var span = bytes.AsSpan(dataStart, frames * frameBytes);
        for (var i = 0; i < samples.Length; i++)
        {
            var offset = i * bytesPerSample;
            samples[i] = format == 3
                ? BinaryPrimitives.ReadSingleLittleEndian(span.Slice(offset, 4))
                : BinaryPrimitives.ReadInt16LittleEndian(span.Slice(offset, 2)) / 32768f;
        }

        return new WavSound(channels, sampleRate, samples);
    }
}
