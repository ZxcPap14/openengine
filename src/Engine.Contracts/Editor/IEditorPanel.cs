namespace OpenEngine.Contracts.Editor;

/// <summary>What the editor currently looks like, given to panels every frame.</summary>
/// <param name="EntityCount">Entities in the open document.</param>
/// <param name="UndoDepth">Edits on the undo stack.</param>
/// <param name="SelectedEntityName">Name of the selected entity, or null when nothing is selected.</param>
public sealed record EditorSnapshot(int EntityCount, int UndoDepth, string? SelectedEntityName);

/// <summary>Per-frame input of a panel draw call.</summary>
/// <param name="Snapshot">Editor state of this frame.</param>
/// <param name="ClickedButtonId">
/// The button the user clicked on the previous frame, or null. Buttons are identified by the
/// strings the panel itself returned in <see cref="EditorPanelContent.Buttons"/>.
/// </param>
public sealed record EditorPanelInput(EditorSnapshot Snapshot, string? ClickedButtonId);

/// <summary>The content a panel shows this frame.</summary>
/// <param name="Lines">Lines of text, top to bottom.</param>
/// <param name="Buttons">Button labels, left to right; a click arrives one frame later.</param>
public sealed record EditorPanelContent(IReadOnlyList<string> Lines, IReadOnlyList<string> Buttons);

/// <summary>A panel the editor shows for an extension: lines of text and buttons, redrawn every frame.</summary>
/// <remarks>
/// The panel may keep state between frames — <see cref="Draw"/> is called on the same instance
/// every frame, and clicks arrive through the input one frame later.
/// </remarks>
public interface IEditorPanel
{
    /// <summary>Stable identifier of the panel.</summary>
    string Id { get; }

    /// <summary>Ordering hint: panels sort by priority, then by id; smaller comes first.</summary>
    int Priority { get; }

    /// <summary>Returns the content to show this frame.</summary>
    /// <param name="input">Editor snapshot plus the button clicked on the previous frame.</param>
    EditorPanelContent Draw(EditorPanelInput input);
}
