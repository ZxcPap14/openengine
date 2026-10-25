namespace OpenEngine.Contracts.Editor;

/// <summary>One editable field of a component, as a custom inspector describes it.</summary>
/// <param name="Name">Field label shown to the user.</param>
/// <param name="Value">Current value as text, in the invariant culture.</param>
/// <param name="ReadOnly">True when the field is displayed but cannot be edited.</param>
public sealed record EditorField(string Name, string Value, bool ReadOnly);

/// <summary>
/// Custom inspector for one component id. The editor draws the fields this interface describes
/// and routes edits back through <see cref="Apply"/>; undo keeps working because the editor
/// wraps the result in its own edit command.
/// </summary>
/// <remarks>
/// Works on raw component bytes, exactly like the scene format: an inspector can describe a
/// component this editor build does not even have registered. <see cref="Apply"/> returns new
/// bytes and never mutates the input array; <c>null</c> means the text did not parse and the
/// edit is dropped.
/// </remarks>
public interface IComponentInspector
{
    /// <summary>Component id this inspector renders.</summary>
    int ComponentId { get; }

    /// <summary>Describes the fields of one component instance.</summary>
    /// <param name="bytes">Raw component bytes as the document stores them.</param>
    IReadOnlyList<EditorField> Describe(byte[] bytes);

    /// <summary>Applies an edited field; returns new bytes, or null when the text does not parse.</summary>
    /// <param name="bytes">Raw component bytes before the edit.</param>
    /// <param name="fieldIndex">Index into the list <see cref="Describe"/> returned.</param>
    /// <param name="text">The edited text.</param>
    byte[]? Apply(byte[] bytes, int fieldIndex, string text);
}
