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
        var names = new Dictionary<Entity, string>(document.Count);
        var parentSceneIds = new Dictionary<Entity, int>(document.Count);

        // The document order is the tree's depth-first order; parents always precede children,
        // so one pass resolves every parent to a scene id that is already known.
        var sceneIdByEntity = new Dictionary<Guid, int>(document.Count);
        foreach (var id in document.Entities)
        {
            var entity = world.Create();
            ids[entity] = document.GetSceneId(id);
            sceneIdByEntity[id] = document.GetSceneId(id);
            names[entity] = document.GetName(id);

            var parent = document.GetParent(id);
            if (parent is not null)
            {
                parentSceneIds[entity] = sceneIdByEntity[parent.Value];
            }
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

        SceneWriter.Write(world, stream, ids, extras, names: names, parentSceneIds: parentSceneIds);
    }

    /// <summary>
    /// Reads a scene into a fresh document; entities arrive in scene-id order, children nested
    /// under their parents in scene-id order.
    /// </summary>
    /// <remarks>
    /// The file stores entities in world order, so the editor's own sibling order does not survive
    /// a round trip — the document order is rebuilt canonical from the parent links.
    /// </remarks>
    public static SceneDocument Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        // The probe world takes the typed components; the document only needs their bytes.
        var probe = new World();
        var result = SceneReader.Read(stream, probe);

        var document = new SceneDocument();
        var bySceneId = new Dictionary<int, Guid>(result.Entities.Count);
        foreach (var pair in result.Entities.OrderBy(pair => pair.Key))
        {
            var sceneId = pair.Key;
            var entity = pair.Value;
            var name = result.Report.Names.TryGetValue(sceneId, out var loaded) && loaded.Length > 0
                ? loaded
                : $"Entity {sceneId}";
            var docId = Guid.NewGuid();
            document.CreateEntity(docId, name, sceneId);
            bySceneId[sceneId] = docId;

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

        // Reparenting in scene-id order appends each child as its parent's last child, so the
        // document ends up in canonical depth-first order with siblings sorted by scene id.
        foreach (var pair in result.Entities.OrderBy(pair => pair.Key))
        {
            if (result.Report.ParentSceneIds.TryGetValue(pair.Key, out var parentSceneId) && parentSceneId != 0)
            {
                document.SetParent(bySceneId[pair.Key], bySceneId[parentSceneId]);
            }
        }

        foreach (var unknown in result.Report.Unknown)
        {
            var docId = bySceneId[unknown.SceneId];
            document.SetComponentBytes(docId, unknown.ComponentId, unknown.Data);
        }

        return document;
    }
}
