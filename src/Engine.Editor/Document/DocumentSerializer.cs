using OpenEngine.Core.ECS;
using OpenEngine.Core.Scenes;

namespace OpenEngine.Editor.Document;

/// <summary>
/// Bridges the document and the canonical binary scene format: writing materializes the document
/// into a throwaway world, reading lifts a scene back into a document.
/// </summary>
/// <remarks>
/// No new file format is introduced — the document is a view over <see cref="SceneWriter"/> and
/// <see cref="SceneReader"/>. Components this build does not know are written back verbatim, so a
/// document edited in a reduced build never silently loses a module's components.
/// </remarks>
public static class DocumentSerializer
{
    /// <summary>Writes the document as a scene; entities serialize in document order.</summary>
    public static void Write(SceneDocument document, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(stream);

        var world = new World();
        var ids = new Dictionary<Entity, int>(document.Count);
        var extras = new List<SceneUnknownComponent>();

        foreach (var id in document.Entities)
        {
            ids[world.Create()] = document.GetSceneId(id);
        }

        // Components are added in a second pass: every entity must exist before its components,
        // because the world may reorder entities as components change archetypes.
        var entities = ids.Keys.ToArray();
        for (var i = 0; i < document.Entities.Count; i++)
        {
            var entityId = document.Entities[i];
            var entity = entities[i];
            foreach (var componentId in document.ComponentIds(entityId).ToArray())
            {
                document.TryGetComponentBytes(entityId, componentId, out var bytes);
                if (ComponentRegistry.GetInfo(componentId) is null)
                {
                    extras.Add(new SceneUnknownComponent(document.GetSceneId(entityId), componentId, bytes!));
                    continue;
                }

                ComponentAccess.Add(world, entity, componentId, bytes!);
            }
        }

        SceneWriter.Write(world, stream, ids, extras);
    }

    /// <summary>Reads a scene into a fresh document; entities arrive in scene-id order.</summary>
    public static SceneDocument Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        // The probe world takes the typed components; the document only needs their bytes.
        var probe = new World();
        var result = SceneReader.Read(stream, probe);

        var document = new SceneDocument();
        foreach (var pair in result.Entities.OrderBy(pair => pair.Key))
        {
            var sceneId = pair.Key;
            var entity = pair.Value;
            var docId = Guid.NewGuid();
            document.CreateEntity(docId, $"Entity {sceneId}", sceneId);

            for (var componentId = 0; componentId < ComponentRegistry.MaxComponents; componentId++)
            {
                if (ComponentRegistry.GetInfo(componentId) is null)
                {
                    continue;
                }

                var bytes = ComponentAccess.Read(probe, entity, componentId);
                if (bytes is not null)
                {
                    document.SetComponentBytes(docId, componentId, bytes);
                }
            }
        }

        foreach (var unknown in result.Report.Unknown)
        {
            var docId = document.Entities.Single(id => document.GetSceneId(id) == unknown.SceneId);
            document.SetComponentBytes(docId, unknown.ComponentId, unknown.Data);
        }

        return document;
    }
}
