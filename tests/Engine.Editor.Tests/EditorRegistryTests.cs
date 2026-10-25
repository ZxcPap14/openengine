using OpenEngine.Contracts.Editor;
using OpenEngine.Editor;
using Xunit;

namespace OpenEngine.Editor.Tests;

public sealed class EditorRegistryTests
{
    [Fact]
    public void RegisterIndexesInspectorsByComponentId()
    {
        var registry = new EditorRegistry();
        var inspector61 = new FakeInspector(61);
        var inspector63 = new FakeInspector(63);
        registry.Register(new FakeExtension("physics", [inspector61, inspector63], []));

        Assert.Equal(1, registry.ExtensionCount);
        Assert.Same(inspector61, registry.InspectorFor(61));
        Assert.Same(inspector63, registry.InspectorFor(63));
        Assert.Null(registry.InspectorFor(62));
    }

    [Fact]
    public void RegisterOrdersPanelsByPriorityThenId()
    {
        var registry = new EditorRegistry();
        registry.Register(new FakeExtension("physics", [], [new FakePanel("bodies", 20), new FakePanel("solver", 10)]));
        registry.Register(new FakeExtension("tools", [], [new FakePanel("assets", 20), new FakePanel("audit", 5)]));

        Assert.Equal(["audit", "solver", "assets", "bodies"], registry.Panels.Select(panel => panel.Id));
    }

    [Fact]
    public void DuplicateInspectorComponentIdThrows()
    {
        var registry = new EditorRegistry();
        registry.Register(new FakeExtension("first", [new FakeInspector(61)], []));

        Assert.Throws<InvalidOperationException>(
            () => registry.Register(new FakeExtension("second", [new FakeInspector(61)], [])));
    }

    [Fact]
    public void DuplicatePanelIdThrows()
    {
        var registry = new EditorRegistry();
        registry.Register(new FakeExtension("first", [], [new FakePanel("bodies", 10)]));

        Assert.Throws<InvalidOperationException>(
            () => registry.Register(new FakeExtension("second", [], [new FakePanel("bodies", 20)])));
    }

    [Fact]
    public void NullExtensionThrows()
    {
        var registry = new EditorRegistry();

        Assert.Throws<ArgumentNullException>(() => registry.Register(null!));
    }

    private sealed class FakeExtension(
        string id,
        IComponentInspector[] inspectors,
        IEditorPanel[] panels) : IEditorExtension
    {
        public string Id { get; } = id;

        public IReadOnlyList<IComponentInspector> Inspectors { get; } = inspectors;

        public IReadOnlyList<IEditorPanel> Panels { get; } = panels;
    }

    private sealed class FakeInspector(int componentId) : IComponentInspector
    {
        public int ComponentId { get; } = componentId;

        public IReadOnlyList<EditorField> Describe(byte[] bytes) => [];

        public byte[]? Apply(byte[] bytes, int fieldIndex, string text) => null;
    }

    private sealed class FakePanel(string id, int priority) : IEditorPanel
    {
        public string Id { get; } = id;

        public int Priority { get; } = priority;

        public EditorPanelContent Draw(EditorPanelInput input) => new([], []);
    }
}
