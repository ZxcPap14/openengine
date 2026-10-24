using OpenEngine.Contracts.Physics;
using OpenEngine.Physics.Conformance;

namespace OpenEngine.Physics.Tests;

/// <summary>Runs the shared physics conformance suite against the Aether adapter.</summary>
public sealed class AetherPhysicsConformanceTests : PhysicsConformanceSuite
{
    /// <inheritdoc />
    protected override IPhysicsWorld CreateWorld() => new AetherPhysicsWorld();
}
