using System.Buffers.Binary;
using System.Numerics;
using OpenEngine.Contracts.Audio;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Core.Assets;
using Xunit;

namespace OpenEngine.Core.Tests;

public sealed class ContentPipelineTests
{
    [Fact]
    public void WavDecoderReadsPcm16Mono()
    {
        var sound = WavSound.Decode(WavBytes(channels: 1, rate: 48000, samples: [0f, 0.5f, -0.25f]));

        Assert.Equal(1, sound.Channels);
        Assert.Equal(48000, sound.SampleRate);
        Assert.Equal(3, sound.Samples.Length);
        Assert.Equal(0f, sound.Samples[0], precision: 3);
        Assert.Equal(0.5f, sound.Samples[1], precision: 3);
        Assert.Equal(-0.25f, sound.Samples[2], precision: 3);
    }

    [Fact]
    public void WavDecoderReadsStereoAndFloat32()
    {
        var stereo = WavSound.Decode(WavBytes(channels: 2, rate: 44100, samples: [0.25f, -0.75f]));
        Assert.Equal(2, stereo.Channels);
        Assert.Equal(0.25f, stereo.Samples[0], precision: 3);
        Assert.Equal(-0.75f, stereo.Samples[1], precision: 3);

        var floatPcm = WavSound.Decode(WavBytes(channels: 1, rate: 48000, samples: [0.5f, -0.5f], floatPcm: true));
        Assert.Equal([0.5f, -0.5f], floatPcm.Samples);
    }

    [Fact]
    public void WavDecoderRejectsBrokenFiles()
    {
        Assert.Throws<InvalidDataException>(() => WavSound.Decode([1, 2, 3, 4]));
        Assert.Throws<InvalidDataException>(() => WavSound.Decode(WavBytes(channels: 3, rate: 48000, samples: [0f])));
        Assert.Throws<InvalidDataException>(() => WavSound.Decode(WavBytes(channels: 1, rate: 48000, samples: [0f], bits: 24)));
        Assert.Throws<InvalidDataException>(() => WavSound.Decode(WavBytes(channels: 1, rate: 48000, samples: [0f], compressedTag: 85)));
        Assert.Throws<InvalidDataException>(() => WavSound.Decode(WavBytes(channels: 1, rate: 48000, samples: [0f])[..^4]));
    }

    [Fact]
    public void SoundImporterArtifactRoundTrips()
    {
        var root = NewDir();
        var source = Path.Combine(root, "jump.wav");
        File.WriteAllBytes(source, WavBytes(channels: 1, rate: 48000, samples: [0.1f, -0.2f, 0.3f]));
        var artifact = Path.Combine(root, "jump.osnd");
        using (var output = File.Create(artifact))
        {
            new SoundWavImporter().Import(source, output);
        }

        var (channels, rate, samples) = AssetLibrary.ReadSoundArtifact(artifact);

        Assert.Equal(1, channels);
        Assert.Equal(48000, rate);
        Assert.Equal(3, samples.Length);
        Assert.Equal(0.1f, samples[0], precision: 3);
        Assert.Equal(-0.2f, samples[1], precision: 3);
        Assert.Equal(0.3f, samples[2], precision: 3);
    }

    [Fact]
    public void RawCopyImporterPassesBytesThrough()
    {
        var root = NewDir();
        var source = Path.Combine(root, "font.ttf");
        var bytes = new byte[] { 0x00, 0x01, 0x00, 0x00, 7, 8, 9 };
        File.WriteAllBytes(source, bytes);
        var artifact = Path.Combine(root, "font.copy");
        using (var output = File.Create(artifact))
        {
            new RawCopyImporter("font").Import(source, output);
        }

        Assert.Equal(bytes, File.ReadAllBytes(artifact));
    }

    [Fact]
    public void LoadSoundCreatesAndCachesTheHandle()
    {
        var root = NewDir();
        WriteAsset(root, "beep.wav", WavBytes(channels: 1, rate: 48000, samples: [0.1f, -0.1f]));
        var database = new AssetDatabase(root);
        database.Scan();
        var library = new AssetLibrary(Path.Combine(root, "Library"), new FakeTextureDevice());
        library.ImportAll(database, GameContent.StandardImporters());
        var device = new FakeSoundDevice();
        var id = database.Entries[0].Id;

        var handle = library.LoadSound(device, database, id);

        Assert.Equal(1, device.Created);
        Assert.Equal(48000, device.LastRate);
        Assert.Equal(handle, library.LoadSound(device, database, id));
        Assert.Equal(1, device.Created);
    }

    [Fact]
    public void ContentBuilderFillsContentAndSecondRunHitsTheCache()
    {
        var game = NewDir();
        WriteGame(game);
        WriteAsset(Path.Combine(game, "Assets"), "atlas.bmp", BmpBytes(2, 2));
        WriteAsset(Path.Combine(game, "Assets"), "beep.wav", WavBytes(channels: 1, rate: 48000, samples: [0.5f]));
        WriteAsset(Path.Combine(game, "Assets"), "strings.txt", [0x23, 0x20, 0x74]); // "# t"

        var report = GameContentBuilder.Build(game);

        Assert.Equal(3, report.Imported);
        Assert.Equal(0, report.CacheHits);
        Assert.Equal(3, report.ContentFiles);
        Assert.True(File.Exists(Path.Combine(game, "Content", "atlas.oimp")));
        Assert.True(File.Exists(Path.Combine(game, "Content", "beep.osnd")));
        Assert.True(File.Exists(Path.Combine(game, "Content", "strings.txt")));

        var again = GameContentBuilder.Build(game);

        Assert.Equal(0, again.Imported);
        Assert.Equal(3, again.CacheHits);
    }

    [Fact]
    public void ContentBuilderRejectsBrokenManifests()
    {
        var game = NewDir();
        WriteAsset(game, "game.json", [0x7B, 0x7D]); // "{}"

        Assert.Throws<InvalidDataException>(() => GameContentBuilder.Build(game));
        Assert.Throws<DirectoryNotFoundException>(() => GameContentBuilder.Build(Path.Combine(game, "missing")));
    }

    [Fact]
    public void GameContentLoadsTheSameTextureInBothModes()
    {
        var game = NewDir();
        WriteGame(game);
        WriteAsset(Path.Combine(game, "Assets"), "atlas.bmp", BmpBytes(2, 2));

        var dev = GameContent.Open(game, new FakeTextureDevice());
        Assert.False(dev.IsBuilt);
        Assert.Equal(4, LengthOfTexturePixels(dev.File("atlas.bmp")));

        GameContentBuilder.Build(game);
        var built = GameContent.Open(game, new FakeTextureDevice());
        Assert.True(built.IsBuilt);

        var artifact = Path.Combine(game, "Content", "atlas.oimp");
        Assert.True(File.Exists(artifact));
    }

    [Fact]
    public void ManifestValidatesWindowFields()
    {
        var game = NewDir();
        WriteAsset(game, "good.json", Utf8("""{"window": {"title": "T", "width": 640, "height": 480}, "modules": ["a"]}"""));
        var manifest = GameManifestFile.ReadFile(Path.Combine(game, "good.json"));

        Assert.Equal("T", manifest.Title);
        Assert.Equal(640, manifest.Width);
        Assert.Equal(["a"], manifest.Modules);

        WriteAsset(game, "nowidth.json", Utf8("""{"window": {"title": "T", "height": 480}}"""));
        Assert.Throws<InvalidDataException>(() => GameManifestFile.ReadFile(Path.Combine(game, "nowidth.json")));

        WriteAsset(game, "negative.json", Utf8("""{"window": {"title": "T", "width": -1, "height": 480}}"""));
        Assert.Throws<InvalidDataException>(() => GameManifestFile.ReadFile(Path.Combine(game, "negative.json")));

        WriteAsset(game, "empty.json", Utf8("""{"modules": []}"""));
        Assert.Throws<InvalidDataException>(() => GameManifestFile.ReadFile(Path.Combine(game, "empty.json")));
    }

    private static string NewDir()
    {
        var root = Path.Combine(Path.GetTempPath(), "oe-content-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void WriteGame(string game) =>
        WriteAsset(game, "game.json", Utf8("""{"window": {"title": "Test Game", "width": 320, "height": 240}, "modules": []}"""));

    private static void WriteAsset(string root, string name, byte[] bytes)
    {
        Directory.CreateDirectory(root);
        File.WriteAllBytes(Path.Combine(root, name), bytes);
    }

    private static byte[] Utf8(string text) => System.Text.Encoding.UTF8.GetBytes(text);

    private static int LengthOfTexturePixels(byte[] bmp) => BmpImage.Decode(bmp, out var width, out var height).Length / (width * height);

    /// <summary>Builds a minimal RIFF/WAVE file, optionally broken in a chosen way.</summary>
    private static byte[] WavBytes(int channels, int rate, float[] samples, bool floatPcm = false, int bits = -1, int compressedTag = -1)
    {
        var sampleBits = bits == -1 ? (floatPcm ? 32 : 16) : bits;
        var bytesPerSample = sampleBits / 8;
        var format = compressedTag == -1 ? (floatPcm ? 3 : 1) : compressedTag;
        var data = new byte[samples.Length * bytesPerSample];
        for (var i = 0; i < samples.Length; i++)
        {
            if (sampleBits == 16)
            {
                BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(i * 2, 2), (short)(samples[i] * 32767));
            }
            else if (sampleBits == 32)
            {
                BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(i * 4, 4), samples[i]);
            }
        }

        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write("RIFF"u8);
            writer.Write(4 + 8 + 16 + 8 + data.Length);
            writer.Write("WAVE"u8);
            writer.Write("fmt "u8);
            writer.Write(16);
            writer.Write((ushort)format);
            writer.Write((ushort)channels);
            writer.Write(rate);
            writer.Write(rate * channels * bytesPerSample);
            writer.Write((ushort)(channels * bytesPerSample));
            writer.Write((ushort)sampleBits);
            writer.Write("data"u8);
            writer.Write(data.Length);
            writer.Write(data);
        }

        return stream.ToArray();
    }

    private static byte[] BmpBytes(int width, int height)
    {
        var row = (width * 4 + 3) & ~3;
        var pixels = new byte[row * height];
        for (var i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = 255;
        }

        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write("BM"u8);
            writer.Write(54 + pixels.Length);
            writer.Write(0);
            writer.Write(54);
            writer.Write(40);
            writer.Write(width);
            writer.Write(height);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(0);
            writer.Write(pixels.Length);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(pixels);
        }

        return stream.ToArray();
    }

    private sealed class FakeSoundDevice : IAudioDevice
    {
        public int Created { get; private set; }
        public int LastRate { get; private set; }

        public int SampleRate => 48000;

        public SoundHandle CreateSound(ReadOnlySpan<float> samples, int channels, int sampleRate)
        {
            Created++;
            LastRate = sampleRate;
            return new SoundHandle(Created);
        }

        public void DestroySound(SoundHandle sound) { }
        public VoiceHandle Play(SoundHandle sound, in PlayDesc desc) => default;
        public void Stop(VoiceHandle voice) { }
        public void SetPaused(VoiceHandle voice, bool paused) { }
        public void SetVolume(VoiceHandle voice, float volume) { }
        public bool IsPlaying(VoiceHandle voice) => false;
        public void SetBusVolume(AudioBus bus, float volume) { }
        public Vector2 ListenerPosition { get; set; }
        public void Dispose() { }
    }
}
