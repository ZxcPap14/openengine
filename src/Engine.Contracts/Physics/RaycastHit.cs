using System.Numerics;

namespace OpenEngine.Contracts.Physics;

/// <summary>Closest body hit by a ray.</summary>
/// <param name="Body">Body that was hit.</param>
/// <param name="Point">Hit point in world units.</param>
/// <param name="Normal">Surface normal at the hit point, unit length.</param>
/// <param name="Distance">Distance along the ray from its origin.</param>
public readonly record struct RaycastHit(BodyHandle Body, Vector2 Point, Vector2 Normal, float Distance);
