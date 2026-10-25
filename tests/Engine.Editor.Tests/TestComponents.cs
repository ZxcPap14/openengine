using OpenEngine.Core.ECS;

namespace OpenEngine.Editor.Tests;

/// <summary>Test component; ids are pinned so the registry stays deterministic across runs.</summary>
internal struct DemoPosition
{
    public float X;
    public float Y;
}

/// <summary>Test component with different size and padding-free layout.</summary>
internal struct DemoSpin
{
    public float Speed;
    public int Phase;
}

internal static class DemoComponents
{
    static DemoComponents()
    {
        ComponentRegistry.Register<DemoPosition>(61);
        ComponentRegistry.Register<DemoSpin>(62);
    }

    public static void Ensure() { }
}
