using System.Numerics;

namespace OpenEngine.Contracts.Physics;

/// <summary>
/// Everything a world needs to create a body. Sensible defaults mean a caller only sets the type,
/// the shape and the position; the rest is tuned per body with <c>with</c>.
/// </summary>
public readonly record struct BodyDesc
{
    /// <summary>Creates a description with the documented defaults.</summary>
    public BodyDesc()
    {
        Type = BodyType.Static;
        Shape = default;
        Position = default;
        Velocity = default;
        Rotation = 0f;
        AngularVelocity = 0f;
        Density = 1f;
        Friction = 0.5f;
        Restitution = 0f;
        GravityScale = 1f;
        IsSensor = false;
        Category = 1;
        CollisionMask = uint.MaxValue;
    }

    /// <summary>Who owns the motion; defaults to <see cref="BodyType.Static"/>.</summary>
    public BodyType Type { get; init; }

    /// <summary>Collider shape; required.</summary>
    public ShapeDesc Shape { get; init; }

    /// <summary>Initial position of the shape's centre in world units.</summary>
    public Vector2 Position { get; init; }

    /// <summary>Initial velocity in units per second.</summary>
    public Vector2 Velocity { get; init; }

    /// <summary>Initial rotation in radians; ignored without rotation support.</summary>
    public float Rotation { get; init; }

    /// <summary>Initial angular velocity in radians per second; ignored without rotation support.</summary>
    public float AngularVelocity { get; init; }

    /// <summary>Mass per square unit; used for dynamic bodies.</summary>
    public float Density { get; init; }

    /// <summary>Coulomb friction coefficient.</summary>
    public float Friction { get; init; }

    /// <summary>Bounciness in <c>[0, 1]</c>; zero means no bounce.</summary>
    public float Restitution { get; init; }

    /// <summary>Multiplier for gravity; zero makes the body float in place.</summary>
    public float GravityScale { get; init; }

    /// <summary>Sensor bodies report contacts but never push or get pushed.</summary>
    public bool IsSensor { get; init; }

    /// <summary>Collision category; at most one bit is expected.</summary>
    public uint Category { get; init; }

    /// <summary>Categories this body collides with; a pair interacts when both masks match.</summary>
    public uint CollisionMask { get; init; }
}
