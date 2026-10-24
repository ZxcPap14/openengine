namespace OpenEngine.Contracts.Audio;

/// <summary>Volume groups; every playing voice belongs to exactly one.</summary>
public enum AudioBus
{
    /// <summary>Scales everything; the other buses multiply on top of it.</summary>
    Master = 0,

    /// <summary>Music tracks.</summary>
    Music = 1,

    /// <summary>Short sound effects.</summary>
    Sfx = 2,

    /// <summary>Dialogue and speech.</summary>
    Voice = 3,
}
