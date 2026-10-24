namespace OpenEngine.Contracts.Audio;

/// <summary>Opaque identifier of a sound owned by the audio device.</summary>
/// <param name="Id">Device-assigned identifier; negative values are invalid.</param>
public readonly record struct SoundHandle(int Id)
{
    /// <summary>Handle that refers to no sound.</summary>
    public static SoundHandle Invalid => new(-1);

    /// <summary>True when the handle refers to a sound.</summary>
    public bool IsValid => Id >= 0;
}
