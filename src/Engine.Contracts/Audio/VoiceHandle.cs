namespace OpenEngine.Contracts.Audio;

/// <summary>An instance of a sound that is playing or is paused.</summary>
/// <param name="Id">Slot index; negative for an invalid handle.</param>
/// <param name="Generation">Generation of the slot when the handle was issued.</param>
/// <remarks>
/// Unlike a <see cref="SoundHandle"/> a voice dies on its own when the sound finishes, so the
/// generation is what lets <see cref="IAudioDevice"/> tell an ended voice from a reused slot.
/// </remarks>
public readonly record struct VoiceHandle(int Id, int Generation)
{
    /// <summary>Handle that refers to no voice.</summary>
    public static VoiceHandle Invalid => new(-1, 0);

    /// <summary>True when the handle refers to a voice.</summary>
    public bool IsValid => Id >= 0;
}
