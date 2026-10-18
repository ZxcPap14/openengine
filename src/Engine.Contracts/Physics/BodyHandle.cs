namespace OpenEngine.Contracts.Physics;

/// <summary>
/// Generational handle of a body. A slot reused after destruction gets a new generation, so a
/// stale handle is rejected instead of silently addressing another body.
/// </summary>
/// <param name="Id">Slot index; negative for an invalid handle.</param>
/// <param name="Generation">Generation of the slot when the handle was issued.</param>
public readonly record struct BodyHandle(int Id, int Generation)
{
    /// <summary>Handle that refers to no body.</summary>
    public static BodyHandle Invalid => new(-1, 0);

    /// <summary>True when the handle has a slot; liveness still needs <see cref="IPhysicsWorld.IsAlive"/>.</summary>
    public bool IsValid => Id >= 0;
}
