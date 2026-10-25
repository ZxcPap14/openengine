using System.Numerics;
using OpenEngine.Editor;
using OpenEngine.Editor.Document;
using OpenEngine.UI;
using Xunit;

namespace OpenEngine.Editor.Tests;

public sealed class HierarchyTests
{
    private static readonly UiRect ListRect = new(10, 10, 200, 300);
    private const float RowHeight = 28f;

    [Fact]
    public void Flatten_Yields_Depth_First_Rows_With_Depths()
    {
        var (document, a, b, c) = Tree();

        var rows = HierarchyFlat.Flatten(document, null);

        Assert.Equal([new HierarchyRow(a, 0), new HierarchyRow(c, 1), new HierarchyRow(b, 0)], rows);
    }

    [Fact]
    public void Flatten_Skips_Collapsed_Subtrees()
    {
        var (document, a, _, _) = Tree();

        var rows = HierarchyFlat.Flatten(document, new HashSet<Guid> { a });

        Assert.Equal([a, document.Entities[2]], rows.Select(row => row.Id));
        Assert.All(rows, row => Assert.Equal(0, row.Depth));
    }

    [Fact]
    public void Flatten_Shows_A_Collapsed_Leaf_Alone()
    {
        var (document, _, b, _) = Tree();

        var rows = HierarchyFlat.Flatten(document, new HashSet<Guid> { b });

        Assert.Equal(3, rows.Count);
    }

    [Fact]
    public void Resolve_Middle_Of_A_Row_Reparents()
    {
        var (document, _, b, _) = Tree();

        var drop = HierarchyDrop.Resolve(document, HierarchyFlat.Flatten(document, null), b, Mouse(100, 24), ListRect, RowHeight, 0f);

        Assert.Equal(HierarchyDropKind.Reparent, drop.Kind);
        Assert.Equal(document.Entities[0], drop.Target);
    }

    [Fact]
    public void Resolve_Top_Of_A_Row_Inserts_Before_It()
    {
        var (document, _, b, _) = Tree();

        var drop = HierarchyDrop.Resolve(document, HierarchyFlat.Flatten(document, null), b, Mouse(100, 43), ListRect, RowHeight, 0f);

        Assert.Equal(HierarchyDropKind.InsertBefore, drop.Kind);
        Assert.Equal(document.Entities[1], drop.Target);
    }

    [Fact]
    public void Resolve_Bottom_Of_A_Row_Inserts_Before_The_Next_Row()
    {
        var (document, _, b, _) = Tree();

        var drop = HierarchyDrop.Resolve(document, HierarchyFlat.Flatten(document, null), b, Mouse(100, 34), ListRect, RowHeight, 0f);

        Assert.Equal(HierarchyDropKind.InsertBefore, drop.Kind);
        Assert.Equal(document.Entities[1], drop.Target);
    }

    [Fact]
    public void Resolve_Bottom_Of_The_Last_Row_Appends_Under_The_Last_Parent()
    {
        var (document, a, b, c) = Tree();
        document.SetParent(c, b);
        var rows = HierarchyFlat.Flatten(document, null);

        // Rows are A, B, C; dragging A to the bottom of C (the last row) makes it the last child
        // of C's parent B.
        var drop = HierarchyDrop.Resolve(document, rows, a, Mouse(100, 90), ListRect, RowHeight, 0f);

        Assert.Equal(HierarchyDropKind.Reparent, drop.Kind);
        Assert.Equal(b, drop.Target);
    }

    [Fact]
    public void Resolve_Swallows_The_Dragged_Row_And_Its_Own_Subtree()
    {
        var (document, a, _, c) = Tree();
        var rows = HierarchyFlat.Flatten(document, null);

        var onChild = HierarchyDrop.Resolve(document, rows, a, Mouse(100, 43), ListRect, RowHeight, 0f);
        var onSelf = HierarchyDrop.Resolve(document, rows, a, Mouse(100, 24), ListRect, RowHeight, 0f);

        Assert.Equal(HierarchyDropKind.None, onChild.Kind);
        Assert.Equal(HierarchyDropKind.None, onSelf.Kind);
    }

    [Fact]
    public void Resolve_Outside_The_List_Is_None()
    {
        var (document, _, b, _) = Tree();
        var rows = HierarchyFlat.Flatten(document, null);

        var beside = HierarchyDrop.Resolve(document, rows, b, Mouse(500, 24), ListRect, RowHeight, 0f);
        var belowContent = HierarchyDrop.Resolve(document, rows, b, Mouse(100, 250), ListRect, RowHeight, 0f);

        Assert.Equal(HierarchyDropKind.None, beside.Kind);
        Assert.Equal(HierarchyDropKind.None, belowContent.Kind);
    }

    private static Vector2 Mouse(float x, float y) => new(x, y);

    /// <summary>Roots A and B, with C parented under A: rows are A(0), C(1), B(0).</summary>
    private static (SceneDocument Document, Guid A, Guid B, Guid C) Tree()
    {
        var document = new SceneDocument();
        var a = document.CreateEntity("A");
        var b = document.CreateEntity("B");
        var c = document.CreateEntity("C");
        document.SetParent(c, a);
        return (document, a, b, c);
    }
}
