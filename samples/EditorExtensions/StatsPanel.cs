using OpenEngine.Contracts.Editor;

namespace EditorExtensions;

/// <summary>
/// Demo panel: editor stats from the snapshot plus a counter of document changes the panel has
/// seen (the undo depth moving), with a button to reset it — a panel with internal state.
/// </summary>
public sealed class StatsPanel : IEditorPanel
{
    private int _changes;
    private int _lastDepth = -1;

    /// <inheritdoc />
    public string Id => "stats";

    /// <inheritdoc />
    public int Priority => 100;

    /// <inheritdoc />
    public EditorPanelContent Draw(EditorPanelInput input)
    {
        if (_lastDepth >= 0 && input.Snapshot.UndoDepth != _lastDepth)
        {
            _changes++;
        }

        _lastDepth = input.Snapshot.UndoDepth;
        if (input.ClickedButtonId == "reset")
        {
            _changes = 0;
        }

        return new EditorPanelContent(
            [
                $"entities: {input.Snapshot.EntityCount}",
                $"undo depth: {input.Snapshot.UndoDepth}",
                $"selected: {input.Snapshot.SelectedEntityName ?? "none"}",
                $"document changes seen: {_changes}",
            ],
            ["reset"]);
    }
}
