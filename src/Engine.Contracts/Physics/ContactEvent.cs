using System.Numerics;

namespace OpenEngine.Contracts.Physics;

/// <summary>
/// One contact reported by a step. Events are queued during <see cref="IPhysicsWorld.Step"/> and
/// exposed by <see cref="IPhysicsWorld.Contacts"/>, so a system reads them on the next tick;
/// a deterministic order matters more than instant delivery.
/// </summary>
public readonly record struct ContactEvent
{
    /// <summary>Creates a contact event.</summary>
    /// <param name="bodyA">First body; <see cref="Normal"/> points from it towards <paramref name="bodyB"/>.</param>
    /// <param name="bodyB">Second body.</param>
    /// <param name="normal">Contact normal, unit length.</param>
    /// <param name="point">Approximate contact point in world units.</param>
    /// <param name="penetration">Overlap depth; zero for an end event.</param>
    /// <param name="isSensor">True when at least one body is a sensor.</param>
    /// <param name="isBegin">True on the first step the pair touches, false when it separates.</param>
    public ContactEvent(
        BodyHandle bodyA,
        BodyHandle bodyB,
        Vector2 normal,
        Vector2 point,
        float penetration,
        bool isSensor,
        bool isBegin)
    {
        BodyA = bodyA;
        BodyB = bodyB;
        Normal = normal;
        Point = point;
        Penetration = penetration;
        IsSensor = isSensor;
        IsBegin = isBegin;
    }

    /// <summary>First body.</summary>
    public BodyHandle BodyA { get; }

    /// <summary>Second body.</summary>
    public BodyHandle BodyB { get; }

    /// <summary>Contact normal, unit length, pointing from <see cref="BodyA"/> to <see cref="BodyB"/>.</summary>
    public Vector2 Normal { get; }

    /// <summary>Approximate contact point.</summary>
    public Vector2 Point { get; }

    /// <summary>Overlap depth; zero for an end event.</summary>
    public float Penetration { get; }

    /// <summary>True when at least one body is a sensor.</summary>
    public bool IsSensor { get; }

    /// <summary>True on the first step the pair touches, false when it separates.</summary>
    public bool IsBegin { get; }
}
