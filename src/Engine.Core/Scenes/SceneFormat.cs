namespace OpenEngine.Core.Scenes;

/// <summary>Binary scene format constants.</summary>
public static class SceneFormat
{
    /// <summary>Current format version; bumped when the layout changes.</summary>
    public const int CurrentVersion = 1;

    /// <summary>File signature, four ASCII bytes.</summary>
    public static ReadOnlySpan<byte> Magic => "OESC"u8;

    /// <summary>Largest component this writer can serialise in one buffer.</summary>
    public const int MaxComponentSize = 256;
}

/// <summary>Raised when a scene stream is corrupt, truncated or written by an incompatible version.</summary>
public sealed class SceneFormatException : Exception
{
    /// <summary>Creates the exception with a message.</summary>
    public SceneFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and an inner exception.</summary>
    public SceneFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>What a scene load produced.</summary>
/// <param name="EntityCount">Entities created in the world.</param>
/// <param name="ComponentCount">Components applied.</param>
/// <param name="SkippedComponentIds">Component ids kept in the file but unknown to this build.</param>
public sealed record SceneLoadReport(int EntityCount, int ComponentCount, IReadOnlyList<int> SkippedComponentIds);
