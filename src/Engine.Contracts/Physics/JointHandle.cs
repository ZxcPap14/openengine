namespace OpenEngine.Contracts.Physics;

/// <summary>Generational handle of a joint; mirrors <see cref="BodyHandle"/>.</summary>
/// <param name="Id">Slot index; negative for an invalid handle.</param>
/// <param name="Generation">Generation of the slot when the handle was issued.</param>
public readonly record struct JointHandle(int Id, int Generation)
{
    /// <summary>Handle that refers to no joint.</summary>
    public static JointHandle Invalid => new(-1, 0);

    /// <summary>True when the handle has a slot.</summary>
    public bool IsValid => Id >= 0;
}
