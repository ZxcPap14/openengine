namespace OpenEngine.Contracts.Physics;

/// <summary>
/// What a physics world can do. The conformance suite reads this instead of assuming Box2D-like
/// features, so a minimal AABB world and a full engine pass the same tests.
/// </summary>
/// <param name="SupportsRotation">Bodies rotate; otherwise rotation stays zero.</param>
/// <param name="SupportsJoints">Joints can be created; otherwise creation is rejected.</param>
/// <param name="SupportsCircles">Circle shapes exist; otherwise only boxes are accepted.</param>
/// <param name="SupportsSensors">Sensors report contacts without resolving them.</param>
/// <param name="SupportsRaycast">Rays can be cast against bodies.</param>
public readonly record struct PhysicsCapabilities(
    bool SupportsRotation,
    bool SupportsJoints,
    bool SupportsCircles,
    bool SupportsSensors,
    bool SupportsRaycast);
