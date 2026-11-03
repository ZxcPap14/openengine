using OpenEngine.Core.ECS;

namespace OpenEngine.Core.Scenes;

/// <summary>Binary scene format constants.</summary>
public static class SceneFormat
{
    /// <summary>Current format version; bumped when the layout changes.</summary>
    /// <remarks>
    /// <para>Version 2 added a stable scene id per entity.</para>
    /// <para>Version 3 added a name and a parent scene id per entity (0 = root); both serve the
    /// editor, which keeps names and hierarchy as document state.</para>
    /// <para>Version 4 appends the dependency table — every <see cref="Assets.AssetRef"/> found in
    /// the written components — after the entities. It sits at the end because the writer learns
    /// the references while it walks them; a tool can read it without registering a single
    /// component type, which is what lets the content build pack only the assets a level uses.</para>
    /// </remarks>
    public const int CurrentVersion = 4;

    /// <summary>Oldest version the reader can still upgrade.</summary>
    public const int OldestVersion = 1;

    /// <summary>Largest number of assets one scene's dependency table can list.</summary>
    public const int MaxAssets = 65536;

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

/// <summary>Raw bytes of a component this build does not know, kept so a re-save does not lose them.</summary>
/// <param name="ComponentId">Component id from the file.</param>
/// <param name="Data">Component bytes.</param>
public sealed record RawComponentRecord(int ComponentId, byte[] Data);

/// <summary>A component that belongs to a scene entity this build could not interpret.</summary>
/// <param name="SceneId">Stable scene id of the entity.</param>
/// <param name="ComponentId">Component id from the file.</param>
/// <param name="Data">Component bytes.</param>
public sealed record SceneUnknownComponent(int SceneId, int ComponentId, byte[] Data);

/// <summary>What a scene load produced.</summary>
/// <param name="EntityCount">Entities created in the world.</param>
/// <param name="ComponentCount">Components applied.</param>
/// <param name="SkippedComponentIds">Component ids kept in the file but unknown to this build.</param>
/// <param name="SceneIds">Stable scene id of each created entity.</param>
/// <param name="Unknown">Raw components that were skipped and can be written back.</param>
/// <param name="Names">Entity name per scene id; empty when the file or migration carried none.</param>
/// <param name="ParentSceneIds">Parent scene id per scene id; 0 means a root entity.</param>
/// <param name="Assets">Asset GUIDs the scene depends on, in file order without duplicates.</param>
public sealed record SceneLoadReport(
    int EntityCount,
    int ComponentCount,
    IReadOnlyList<int> SkippedComponentIds,
    IReadOnlyDictionary<Entity, int> SceneIds,
    IReadOnlyList<SceneUnknownComponent> Unknown,
    IReadOnlyDictionary<int, string> Names,
    IReadOnlyDictionary<int, int> ParentSceneIds,
    IReadOnlyList<Guid> Assets);

/// <summary>Result of reading a scene: the report plus the id mapping used to build it.</summary>
/// <param name="Report">Summary of the load.</param>
/// <param name="Entities">Scene id to created entity.</param>
public sealed record SceneReadResult(SceneLoadReport Report, IReadOnlyDictionary<int, Entity> Entities);
