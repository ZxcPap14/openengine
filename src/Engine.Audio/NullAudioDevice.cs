using OpenEngine.Contracts.Audio;

namespace OpenEngine.Audio;

/// <summary>
/// Device that mixes into nothing and records what it was asked to do. Used by tests and by
/// headless runs, and it is the proof that the audio device really is replaceable.
/// </summary>
/// <remarks>
/// Nothing mixes in the background: the mixer only advances when the test calls
/// <see cref="Advance"/>, which stands in for the passage of real time.
/// </remarks>
public sealed class NullAudioDevice : IAudioDevice
{
    private readonly Mixer _mixer;
    private float[] _scratch = new float[4096];

    /// <summary>Creates a null device mixing at 48 kHz.</summary>
    /// <param name="sampleRate">Mixer output rate, in hertz.</param>
    public NullAudioDevice(int sampleRate = 48000) => _mixer = new Mixer(sampleRate);

    /// <inheritdoc />
    public int SampleRate => _mixer.SampleRate;

    /// <summary>Number of sounds created so far; sound ids are never reused.</summary>
    public int SoundsCreated { get; private set; }

    /// <summary>Number of voices started.</summary>
    public int VoicesStarted { get; private set; }

    /// <summary>Number of stop requests.</summary>
    public int StopRequests { get; private set; }

    /// <summary>Total frames mixed by <see cref="Advance"/>, in frames per channel.</summary>
    public long FramesMixed { get; private set; }

    /// <summary>Commands dropped because the queue was full.</summary>
    public long DroppedCommands => _mixer.DroppedCommands;

    /// <summary>Drives the mixer for <paramref name="seconds"/> of virtual time.</summary>
    /// <param name="seconds">How much time passes; mixed in one call.</param>
    public void Advance(float seconds)
    {
        var frames = (int)(seconds * _mixer.SampleRate);
        if (_scratch.Length < frames * 2)
        {
            _scratch = new float[frames * 2];
        }

        _mixer.Mix(_scratch, frames);
        FramesMixed += frames;
    }

    /// <inheritdoc />
    public SoundHandle CreateSound(ReadOnlySpan<float> samples, int channels, int sampleRate)
    {
        SoundsCreated++;
        return _mixer.CreateSound(samples, channels, sampleRate);
    }

    /// <inheritdoc />
    public void DestroySound(SoundHandle sound) => _mixer.DestroySound(sound);

    /// <inheritdoc />
    public VoiceHandle Play(SoundHandle sound, in PlayDesc desc)
    {
        var handle = _mixer.Play(sound, in desc);
        VoicesStarted++;
        return handle;
    }

    /// <inheritdoc />
    public void Stop(VoiceHandle voice)
    {
        StopRequests++;
        _mixer.Stop(voice);
    }

    /// <inheritdoc />
    public void SetPaused(VoiceHandle voice, bool paused) => _mixer.SetPaused(voice, paused);

    /// <inheritdoc />
    public void SetVolume(VoiceHandle voice, float volume) => _mixer.SetVolume(voice, volume);

    /// <inheritdoc />
    public bool IsPlaying(VoiceHandle voice) => _mixer.IsPlaying(voice);

    /// <inheritdoc />
    public void SetBusVolume(AudioBus bus, float volume) => _mixer.SetBusVolume(bus, volume);

    /// <inheritdoc />
    public System.Numerics.Vector2 ListenerPosition
    {
        get => _mixer.ListenerPosition;
        set => _mixer.ListenerPosition = value;
    }

    /// <inheritdoc />
    public void Dispose() { }
}
