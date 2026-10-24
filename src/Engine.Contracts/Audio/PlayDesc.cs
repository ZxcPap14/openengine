using System.Numerics;

namespace OpenEngine.Contracts.Audio;

/// <summary>How a voice plays its sound. Pure data: the device receives a copy.</summary>
/// <param name="Bus">Volume group the voice belongs to.</param>
/// <param name="Volume">Voice volume on top of the bus; 1 keeps the sound as authored.</param>
/// <param name="Pitch">Playback rate; 0.25 plays at a quarter speed, 4 at four times.</param>
/// <param name="Position">
/// World position of the source, heard relative to <see cref="IAudioDevice.ListenerPosition"/>.
/// <c>null</c> plays non-positionally: full volume, centred.
/// </param>
/// <param name="Loop">True to restart the sound from the beginning when it ends.</param>
public readonly record struct PlayDesc(
    AudioBus Bus = AudioBus.Sfx,
    float Volume = 1f,
    float Pitch = 1f,
    Vector2? Position = null,
    bool Loop = false)
{
    /// <summary>
    /// Declared explicitly because an object initializer on a struct zeroes first: without this
    /// constructor <c>new PlayDesc { Bus = ... }</c> would start with pitch 0.
    /// </summary>
    public PlayDesc()
        : this(AudioBus.Sfx, 1f, 1f, null, false)
    {
    }
}
