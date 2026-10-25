using OpenEngine.Core.ECS;
using OpenEngine.Core.Scenes;
using OpenEngine.Editor.Document;

namespace OpenEngine.Editor;

/// <summary>
/// One snapshot-play run: the document is serialized and loaded into a fresh world, the editor
/// keeps editing the document, and stopping discards the world entirely.
/// </summary>
/// <remarks>
/// This is the whole play-mode contract from the design: snapshot, not synchronization. The world
/// is created by the game — phases and systems belong to it, not to the editor. Changes made in
/// play mode do not survive <see cref="Stop"/> by construction; persisting them later will be an
/// explicit "apply" action.
/// </remarks>
public sealed class PlaySession
{
    private World? _world;

    private PlaySession(World world) => _world = world;

    /// <summary>The live world; valid until <see cref="Stop"/>.</summary>
    public World World => _world ?? throw new InvalidOperationException("The play session is stopped.");

    /// <summary>Whether the session still has a live world.</summary>
    public bool IsPlaying => _world is not null;

    /// <summary>Serializes the document and loads it into a fresh world.</summary>
    public static PlaySession Start(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        using var stream = new MemoryStream();
        DocumentSerializer.Write(document, stream);
        stream.Position = 0;

        var world = new World();
        SceneReader.Read(stream, world);
        return new PlaySession(world);
    }

    /// <summary>Discards the world; the document is untouched.</summary>
    public void Stop() => _world = null;
}
