namespace OpenEngine.Contracts.Physics;

/// <summary>Collider shape kinds the contract can describe.</summary>
public enum ShapeKind
{
    /// <summary>Axis-aligned box in world units; the only shape a tile platformer needs.</summary>
    Box,

    /// <summary>Circle in world units.</summary>
    Circle,
}
