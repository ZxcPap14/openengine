using System.Numerics;

namespace OpenEngine.Contracts.Audio;

/// <summary>
/// Output device. One of the replaceable subsystems: the engine talks to this interface and
/// never to WASAPI, a null implementation or a future backend.
/// </summary>
/// <remarks>
/// <para>
/// Sounds are shared clips owned by the device; voices are per-play instances that die on their
/// own when the sound ends. A voice handle whose generation no longer matches — the voice ended
/// and its slot was reused, or the voice was stopped — is treated as ended: <see cref="Stop"/>,
/// <see cref="SetPaused"/> and <see cref="SetVolume"/> ignore it and <see cref="IsPlaying"/>
/// reports false, so the game never has to guard against the natural death of a sound.
/// </para>
/// <para>
/// The device does not own a clock: the game calls <see cref="Play"/> when something happens and
/// the device keeps mixing in the background. Commands are queued and take effect when the
/// mixing thread picks them up, which is well within one output frame.
/// </para>
/// </remarks>
public interface IAudioDevice : IDisposable
{
    /// <summary>Sample rate of the output stream, in hertz.</summary>
    int SampleRate { get; }

    /// <summary>Creates an immutable sound owned by the device.</summary>
    /// <param name="samples">Interleaved float PCM in [-1, 1]; mono or stereo.</param>
    /// <param name="channels">1 for mono, 2 for stereo.</param>
    /// <param name="sampleRate">Sample rate of the data, in hertz.</param>
    /// <returns>The new handle.</returns>
    /// <exception cref="ArgumentException">The data, channel count or rate is invalid.</exception>
    SoundHandle CreateSound(ReadOnlySpan<float> samples, int channels, int sampleRate);

    /// <summary>
    /// Destroys a sound. Voices that still play it are stopped; their handles report ended.
    /// </summary>
    /// <param name="sound">Handle returned by <see cref="CreateSound"/>.</param>
    /// <exception cref="InvalidOperationException">The handle is stale.</exception>
    void DestroySound(SoundHandle sound);

    /// <summary>Starts a new voice playing the sound.</summary>
    /// <param name="sound">Handle returned by <see cref="CreateSound"/>.</param>
    /// <param name="desc">How the voice plays.</param>
    /// <returns>The new voice handle.</returns>
    /// <exception cref="ArgumentException">The description is invalid.</exception>
    /// <exception cref="InvalidOperationException">The sound handle is stale.</exception>
    VoiceHandle Play(SoundHandle sound, in PlayDesc desc);

    /// <summary>Stops a voice; the handle reports ended afterwards.</summary>
    /// <param name="voice">Handle returned by <see cref="Play"/>.</param>
    void Stop(VoiceHandle voice);

    /// <summary>Pauses or resumes a voice.</summary>
    /// <param name="voice">Handle returned by <see cref="Play"/>.</param>
    /// <param name="paused">True to pause, false to resume.</param>
    void SetPaused(VoiceHandle voice, bool paused);

    /// <summary>Sets the voice volume on top of its bus.</summary>
    /// <param name="voice">Handle returned by <see cref="Play"/>.</param>
    /// <param name="volume">New volume; 1 keeps the sound as authored.</param>
    /// <exception cref="ArgumentOutOfRangeException">The volume is negative or not finite.</exception>
    void SetVolume(VoiceHandle voice, float volume);

    /// <summary>True while the voice is audible; false once it ended, was stopped or is stale.</summary>
    /// <param name="voice">Handle returned by <see cref="Play"/>.</param>
    /// <returns>Liveness.</returns>
    bool IsPlaying(VoiceHandle voice);

    /// <summary>Sets the volume of a bus. Buses multiply, so Master scales everything.</summary>
    /// <param name="bus">The bus.</param>
    /// <param name="volume">New volume; 1 means untouched.</param>
    /// <exception cref="ArgumentOutOfRangeException">The volume is negative or not finite.</exception>
    void SetBusVolume(AudioBus bus, float volume);

    /// <summary>World position sounds are heard from, usually the camera.</summary>
    Vector2 ListenerPosition { get; set; }
}
