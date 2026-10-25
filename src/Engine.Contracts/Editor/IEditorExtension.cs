namespace OpenEngine.Contracts.Editor;

/// <summary>
/// Extension point of the editor: custom inspectors for components and panels. A module
/// implements this interface to show its own data in the editor without touching editor code
/// (ADR-10); modules reference only contracts, so the interface lives here.
/// </summary>
/// <remarks>
/// The host renders what extensions describe — inspectors as editable fields, panels as lines of
/// text with buttons — so no UI types cross this boundary. Free-form drawing is a later step,
/// when a real consumer needs it.
/// </remarks>
public interface IEditorExtension
{
    /// <summary>Stable identifier of the extension; shown in diagnostics.</summary>
    string Id { get; }

    /// <summary>Custom inspectors this extension provides, one per component id.</summary>
    IReadOnlyList<IComponentInspector> Inspectors { get; }

    /// <summary>Panels this extension adds to the editor.</summary>
    IReadOnlyList<IEditorPanel> Panels { get; }
}
