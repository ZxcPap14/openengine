namespace OpenEngine.Editor.Document;

/// <summary>
/// Undo/redo over the document: executed commands go on the undo stack, undone ones wait on the
/// redo stack, and a fresh edit clears the redo branch.
/// </summary>
/// <remarks>
/// History owns no depth limit and no coalescing: edits are rare (user actions), commands are
/// small, and both features would only matter under profiler evidence.
/// </remarks>
public sealed class DocumentHistory
{
    private readonly SceneDocument _document;
    private readonly Stack<IDocumentCommand> _undo = [];
    private readonly Stack<IDocumentCommand> _redo = [];

    /// <summary>Creates history bound to one document.</summary>
    public DocumentHistory(SceneDocument document) =>
        _document = document ?? throw new ArgumentNullException(nameof(document));

    /// <summary>Whether an undo is possible.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>Whether a redo is possible.</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Number of commands on the undo stack.</summary>
    public int Depth => _undo.Count;

    /// <summary>Executes the command and makes it the newest undo entry.</summary>
    public void Execute(IDocumentCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Do(_document);
        _undo.Push(command);
        _redo.Clear();
    }

    /// <summary>Undoes the newest command; returns false when history is empty.</summary>
    public bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        var command = _undo.Pop();
        command.Undo(_document);
        _redo.Push(command);
        return true;
    }

    /// <summary>Redoes the most recently undone command; returns false when there is none.</summary>
    public bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        var command = _redo.Pop();
        command.Do(_document);
        _undo.Push(command);
        return true;
    }
}
