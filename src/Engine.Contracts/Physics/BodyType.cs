namespace OpenEngine.Contracts.Physics;

/// <summary>
/// Who owns the body's motion. Dynamics are advanced by the physics world; kinematics and
/// statics are written by the game, and the world only reports collisions.
/// </summary>
public enum BodyType
{
    /// <summary>Never moves; infinite mass.</summary>
    Static,

    /// <summary>Moves with its velocity but is not affected by gravity or contacts.</summary>
    Kinematic,

    /// <summary>Moved by gravity and contacts; infinite mass is not assumed.</summary>
    Dynamic,
}
