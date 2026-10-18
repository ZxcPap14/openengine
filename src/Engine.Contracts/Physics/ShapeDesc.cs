using System.Numerics;

namespace OpenEngine.Contracts.Physics;

/// <summary>
/// A collider shape. A box is described by its half extents; a circle by its radius. Rotation of a
/// box is a capability, not a promise: a world without <see cref="PhysicsCapabilities.SupportsRotation"/>
/// keeps boxes axis-aligned.
/// </summary>
public readonly record struct ShapeDesc
{
    private ShapeDesc(ShapeKind kind, Vector2 halfExtents, float radius)
    {
        Kind = kind;
        HalfExtents = halfExtents;
        Radius = radius;
    }

    /// <summary>Shape kind.</summary>
    public ShapeKind Kind { get; }

    /// <summary>Half extents of a box; zero for a circle.</summary>
    public Vector2 HalfExtents { get; }

    /// <summary>Radius of a circle; zero for a box.</summary>
    public float Radius { get; }

    /// <summary>Half extents of the shape's axis-aligned bounds.</summary>
    public Vector2 BoundsHalfExtents => Kind == ShapeKind.Box ? HalfExtents : new Vector2(Radius);

    /// <summary>Creates a box shape.</summary>
    /// <param name="halfExtents">Half width and half height; both must be positive.</param>
    /// <returns>The shape.</returns>
    public static ShapeDesc Box(Vector2 halfExtents) => new(ShapeKind.Box, halfExtents, 0f);

    /// <summary>Creates a circle shape.</summary>
    /// <param name="radius">Radius; must be positive.</param>
    /// <returns>The shape.</returns>
    public static ShapeDesc Circle(float radius) => new(ShapeKind.Circle, default, radius);
}
