namespace OpenEngine.Contracts.Physics;

/// <summary>Joint kinds the contract can describe.</summary>
public enum JointKind
{
    /// <summary>Two bodies kept at a distance, optionally within a range.</summary>
    Distance,

    /// <summary>Two bodies sharing a pivot and rotating freely around it.</summary>
    Revolute,
}
