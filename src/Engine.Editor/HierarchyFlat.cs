using OpenEngine.Editor.Document;

namespace OpenEngine.Editor;

/// <summary>One visible row of the hierarchy panel.</summary>
/// <param name="Id">Document entity shown in the row.</param>
/// <param name="Depth">0 for roots, one more per parent level.</param>
public readonly record struct HierarchyRow(Guid Id, int Depth);

/// <summary>Turns the document's depth-first entity order into the rows the hierarchy panel shows.</summary>
/// <remarks>
/// Pure on purpose: the panel is a dumb consumer, and flattening with collapsed nodes stays
/// testable without a device.
/// </remarks>
public static class HierarchyFlat
{
    /// <summary>
    /// Flattens the document into visible rows; the subtree of a collapsed entity is skipped.
    /// A collapsed entity without children simply shows alone.
    /// </summary>
    public static IReadOnlyList<HierarchyRow> Flatten(SceneDocument document, IReadOnlySet<Guid>? collapsed)
    {
        ArgumentNullException.ThrowIfNull(document);

        var rows = new List<HierarchyRow>(document.Count);
        var skipDepth = -1;
        foreach (var id in document.Entities)
        {
            var depth = DepthOf(document, id);
            if (skipDepth >= 0)
            {
                if (depth > skipDepth)
                {
                    continue;
                }

                skipDepth = -1;
            }

            rows.Add(new HierarchyRow(id, depth));
            if (collapsed is not null && collapsed.Contains(id))
            {
                skipDepth = depth;
            }
        }

        return rows;
    }

    private static int DepthOf(SceneDocument document, Guid id)
    {
        var depth = 0;
        for (var parent = document.GetParent(id); parent is not null; parent = document.GetParent(parent.Value))
        {
            depth++;
        }

        return depth;
    }
}
