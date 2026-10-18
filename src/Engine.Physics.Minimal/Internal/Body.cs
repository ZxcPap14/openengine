using System.Numerics;
using OpenEngine.Contracts.Physics;

namespace OpenEngine.Physics.Minimal.Internal;

/// <summary>Storage for one body slot.</summary>
internal struct Body
{
    public BodyDesc Desc;
    public int Generation;
    public bool Alive;
    public float InvMass;
    public Vector2 HalfExtents;
    public Vector2 Position;
    public Vector2 Velocity;
    public float Rotation;
    public float AngularVelocity;
    public Vector2 PreviousPosition;
    public float PreviousRotation;
}
