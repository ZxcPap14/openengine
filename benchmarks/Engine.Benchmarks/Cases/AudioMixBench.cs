using OpenEngine.Audio;

namespace OpenEngine.Benchmarks.Cases;

/// <summary>
/// Measures one mixer pass over 256 simultaneous positional voices in a 1 024-frame buffer:
/// the budget prices the mix itself, the only audio work the frame budget owns — the WASAPI
/// render thread runs beside the frame, not inside it.
/// </summary>
internal sealed class AudioMixBench : BenchCase
{
    private const int Voices = 256;
    private const int Frames = 1024;
    private const int Rate = 48000;

    private Mixer _mixer = null!;
    private float[] _buffer = null!;

    /// <inheritdoc />
    public override string Name => $"audio.mix.{Voices}";

    /// <inheritdoc />
    public override void Setup()
    {
        _mixer = new Mixer(Rate);

        // A one-second tone; every voice loops so the mix has no end-of-sound work.
        var samples = new float[Rate];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = System.MathF.Sin(i * System.MathF.PI * 2f * 440f / Rate) * 0.1f;
        }

        var sound = _mixer.CreateSound(samples, 1, Rate);
        for (var i = 0; i < Voices; i++)
        {
            _mixer.Play(sound, new OpenEngine.Contracts.Audio.PlayDesc
            {
                Loop = true,
                Position = new System.Numerics.Vector2((i % 32) * 64f, (i / 32) * 64f),
                Pitch = 1f + (i % 8) * 0.0625f,
            });
        }

        // Drain the play commands once, the way the render thread would at startup.
        _buffer = new float[Frames * 2];
        _mixer.Mix(_buffer, 1);
    }

    /// <inheritdoc />
    public override void Iterate() => _mixer.Mix(_buffer, Frames);
}
