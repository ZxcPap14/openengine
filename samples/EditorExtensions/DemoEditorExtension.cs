using OpenEngine.Contracts.Editor;

namespace EditorExtensions;

/// <summary>
/// The demo editor extension: a custom inspector for the demo sprite component and a stats
/// panel. Lives in its own assembly that references only the contracts — the same dependency
/// rule modules follow (ADR-06).
/// </summary>
public sealed class DemoEditorExtension : IEditorExtension
{
    /// <inheritdoc />
    public string Id => "demo";

    /// <inheritdoc />
    public IReadOnlyList<IComponentInspector> Inspectors { get; } = [new DemoSpriteInspector()];

    /// <inheritdoc />
    public IReadOnlyList<IEditorPanel> Panels { get; } = [new StatsPanel()];
}
