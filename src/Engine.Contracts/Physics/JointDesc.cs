using System.Numerics;

namespace OpenEngine.Contracts.Physics;

/// <summary>
/// Description of a joint. Anchors are local to each body; lengths are in world units. A world
/// without <see cref="PhysicsCapabilities.SupportsJoints"/> rejects creation with
/// <see cref="NotSupportedException"/>.
/// </summary>
public readonly record struct JointDesc
{
    /// <summary>Joint kind.</summary>
    public JointKind Kind { get; init; }

    /// <summary>First body.</summary>
    public BodyHandle BodyA { get; init; }

    /// <summary>Second body.</summary>
    public BodyHandle BodyB { get; init; }

    /// <summary>Anchor on <see cref="BodyA"/>, local to the body.</summary>
    public Vector2 LocalAnchorA { get; init; }

    /// <summary>Anchor on <see cref="BodyB"/>, local to the body.</summary>
    public Vector2 LocalAnchorB { get; init; }

    /// <summary>Target distance; zero means "keep the current distance".</summary>
    public float Length { get; init; }

    /// <summary>Lower bound of the allowed distance; zero disables the range.</summary>
    public float MinLength { get; init; }

    /// <summary>Upper bound of the allowed distance; zero disables the range.</summary>
    public float MaxLength { get; init; }

    /// <summary>Whether the two bodies also collide with each other.</summary>
    public bool CollideConnected { get; init; }

    /// <summary>Creates a distance joint.</summary>
    /// <param name="bodyA">First body.</param>
    /// <param name="bodyB">Second body.</param>
    /// <param name="length">Target distance; zero keeps the current one.</param>
    /// <returns>The description.</returns>
    public static JointDesc Distance(BodyHandle bodyA, BodyHandle bodyB, float length = 0f) => new()
    {
        Kind = JointKind.Distance,
        BodyA = bodyA,
        BodyB = bodyB,
        Length = length,
    };

    /// <summary>Creates a revolute joint.</summary>
    /// <param name="bodyA">First body.</param>
    /// <param name="bodyB">Second body.</param>
    /// <param name="localAnchorA">Pivot in the local space of the first body.</param>
    /// <param name="localAnchorB">Pivot in the local space of the second body.</param>
    /// <returns>The description.</returns>
    public static JointDesc Revolute(BodyHandle bodyA, BodyHandle bodyB, Vector2 localAnchorA, Vector2 localAnchorB) => new()
    {
        Kind = JointKind.Revolute,
        BodyA = bodyA,
        BodyB = bodyB,
        LocalAnchorA = localAnchorA,
        LocalAnchorB = localAnchorB,
    };
}
