using OpenEngine.Contracts.Physics;
using OpenEngine.Physics.Conformance;

namespace OpenEngine.Physics.Minimal.Tests;

/// <summary>Runs the shared physics conformance suite against the minimal AABB world.</summary>
public sealed class MinimalPhysicsConformanceTests : PhysicsConformanceSuite
{
    /// <inheritdoc />
    protected override IPhysicsWorld CreateWorld() => new PhysicsWorld();
}
