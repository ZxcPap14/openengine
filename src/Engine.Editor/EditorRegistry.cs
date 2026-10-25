using OpenEngine.Contracts.Editor;

namespace OpenEngine.Editor;

/// <summary>
/// Host-side registry of editor extensions: custom inspectors by component id and panels in
/// priority order. The application owns an instance — there is no global registry.
/// </summary>
public sealed class EditorRegistry
{
    private readonly Dictionary<int, IComponentInspector> _inspectors = [];
    private readonly List<IEditorPanel> _panels = [];

    /// <summary>Number of registered extensions.</summary>
    public int ExtensionCount { get; private set; }

    /// <summary>Registered panels, sorted by priority and then by id; smaller priority comes first.</summary>
    public IReadOnlyList<IEditorPanel> Panels => _panels;

    /// <summary>Registers everything the extension provides; duplicate ids fail loudly.</summary>
    /// <remarks>
    /// Two inspectors for one component id, or two panels with one id, mean a conflict the editor
    /// cannot resolve silently — the exception names the offending extension.
    /// </remarks>
    public void Register(IEditorExtension extension)
    {
        ArgumentNullException.ThrowIfNull(extension);

        foreach (var inspector in extension.Inspectors)
        {
            if (!_inspectors.TryAdd(inspector.ComponentId, inspector))
            {
                throw new InvalidOperationException(
                    $"Extension '{extension.Id}' repeats the inspector for component {inspector.ComponentId}.");
            }
        }

        foreach (var panel in extension.Panels)
        {
            if (_panels.Any(existing => existing.Id == panel.Id))
            {
                throw new InvalidOperationException($"Extension '{extension.Id}' repeats the panel id '{panel.Id}'.");
            }

            _panels.Add(panel);
        }

        _panels.Sort((left, right) => left.Priority != right.Priority ? left.Priority.CompareTo(right.Priority) : string.CompareOrdinal(left.Id, right.Id));
        ExtensionCount++;
    }

    /// <summary>The custom inspector for a component id, or null when the generic field walk renders it.</summary>
    public IComponentInspector? InspectorFor(int componentId) =>
        _inspectors.TryGetValue(componentId, out var inspector) ? inspector : null;
}
