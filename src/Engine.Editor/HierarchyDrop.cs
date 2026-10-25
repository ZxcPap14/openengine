using System.Numerics;
using OpenEngine.Editor.Document;
using OpenEngine.UI;

namespace OpenEngine.Editor;

/// <summary>What a hierarchy drop does.</summary>
public enum HierarchyDropKind
{
    /// <summary>The drop is ignored: outside the list, on the dragged entity or into its own subtree.</summary>
    None,

    /// <summary>The dragged entity becomes the last child of the target.</summary>
    Reparent,

    /// <summary>The dragged subtree lands as the sibling right before the target.</summary>
    InsertBefore,
}

/// <summary>Resolved drop of a hierarchy drag: the kind and the entity it acts on.</summary>
/// <param name="Kind">What the drop does.</param>
/// <param name="Target">
/// Entity the drop acts on: the new parent for <see cref="HierarchyDropKind.Reparent"/> (null =
/// become the last root), the sibling to insert before for <see cref="HierarchyDropKind.InsertBefore"/>.
/// </param>
public sealed record HierarchyDrop(HierarchyDropKind Kind, Guid? Target)
{
    /// <summary>A drop that changes nothing.</summary>
    public static HierarchyDrop None { get; } = new(HierarchyDropKind.None, null);

    /// <summary>
    /// Resolves where a dragged entity lands. The middle of a row makes it a child of that row's
    /// entity; the top and bottom edges insert it between rows. The dragged row and its own
    /// subtree swallow the drop.
    /// </summary>
    /// <param name="document">Document the dragged entity belongs to.</param>
    /// <param name="rows">Visible rows of the hierarchy panel, top to bottom.</param>
    /// <param name="dragged">Entity being dragged.</param>
    /// <param name="mouse">Pointer position in window pixels.</param>
    /// <param name="listRect">Panel rect the rows are laid out in.</param>
    /// <param name="rowHeight">Height of one row in pixels.</param>
    /// <param name="scroll">How far the rows are scrolled up inside the rect.</param>
    public static HierarchyDrop Resolve(
        SceneDocument document,
        IReadOnlyList<HierarchyRow> rows,
        Guid dragged,
        Vector2 mouse,
        UiRect listRect,
        float rowHeight,
        float scroll)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0 || rowHeight <= 0f || !listRect.Contains(mouse))
        {
            return None;
        }

        var local = mouse.Y - listRect.Y + scroll;
        var index = (int)(local / rowHeight);
        if (index < 0 || index >= rows.Count)
        {
            return None;
        }

        var target = rows[index].Id;
        if (target == dragged || document.IsDescendantOf(target, dragged))
        {
            return None;
        }

        var positionInRow = local - (index * rowHeight);
        if (positionInRow < rowHeight * 0.3f)
        {
            return new HierarchyDrop(HierarchyDropKind.InsertBefore, target);
        }

        if (positionInRow > rowHeight * 0.7f)
        {
            // The bottom edge inserts before the next row; below the last row the dragged entity
            // becomes the last child of the last row's parent.
            if (index + 1 < rows.Count)
            {
                var next = rows[index + 1].Id;
                if (next == dragged || document.IsDescendantOf(next, dragged))
                {
                    return None;
                }

                return new HierarchyDrop(HierarchyDropKind.InsertBefore, next);
            }

            return new HierarchyDrop(HierarchyDropKind.Reparent, document.GetParent(rows[^1].Id));
        }

        return new HierarchyDrop(HierarchyDropKind.Reparent, target);
    }
}
