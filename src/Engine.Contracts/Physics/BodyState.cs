using System.Numerics;

namespace OpenEngine.Contracts.Physics;

/// <summary>
/// State of a body after a step. <see cref="PreviousPosition"/> and <see cref="PreviousRotation"/>
/// are the pose at the start of the step, so the renderer can interpolate without another history
/// pass.
/// </summary>
public readonly record struct BodyState
{
    /// <summary>Creates a state.</summary>
    /// <param name="position">Centre in world units.</param>
    /// <param name="rotation">Rotation in radians.</param>
    /// <param name="velocity">Linear velocity in units per second.</param>
    /// <param name="angularVelocity">Angular velocity in radians per second.</param>
    /// <param name="previousPosition">Centre at the start of the step.</param>
    /// <param name="previousRotation">Rotation at the start of the step.</param>
    public BodyState(
        Vector2 position,
        float rotation,
        Vector2 velocity,
        float angularVelocity,
        Vector2 previousPosition,
        float previousRotation)
    {
        Position = position;
        Rotation = rotation;
        Velocity = velocity;
        AngularVelocity = angularVelocity;
        PreviousPosition = previousPosition;
        PreviousRotation = previousRotation;
    }

    /// <summary>Centre in world units.</summary>
    public Vector2 Position { get; }

    /// <summary>Rotation in radians.</summary>
    public float Rotation { get; }

    /// <summary>Linear velocity in units per second.</summary>
    public Vector2 Velocity { get; }

    /// <summary>Angular velocity in radians per second.</summary>
    public float AngularVelocity { get; }

    /// <summary>Centre at the start of the last step.</summary>
    public Vector2 PreviousPosition { get; }

    /// <summary>Rotation at the start of the last step.</summary>
    public float PreviousRotation { get; }

    /// <summary>Interpolates the centre for rendering at <paramref name="alpha"/>.</summary>
    /// <param name="alpha">Fraction of the step already elapsed, in <c>[0, 1]</c>.</param>
    /// <returns>Interpolated centre.</returns>
    public Vector2 InterpolatePosition(float alpha) => Vector2.Lerp(PreviousPosition, Position, alpha);

    /// <summary>Interpolates the rotation for rendering at <paramref name="alpha"/>.</summary>
    /// <param name="alpha">Fraction of the step already elapsed, in <c>[0, 1]</c>.</param>
    /// <returns>Interpolated rotation in radians.</returns>
    public float InterpolateRotation(float alpha) => PreviousRotation + ((Rotation - PreviousRotation) * alpha);
}
