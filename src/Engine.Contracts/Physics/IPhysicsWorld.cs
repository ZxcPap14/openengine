using System.Numerics;

namespace OpenEngine.Contracts.Physics;

/// <summary>
/// A physics world behind the engine's own vocabulary. One of the replaceable subsystems: the
/// default is a minimal AABB implementation, and an adapter over a full engine (Aether) implements
/// the same interface without leaking its types.
/// </summary>
/// <remarks>
/// <para>
/// Dynamic bodies belong to the world: <see cref="Step"/> integrates them, and the game reads the
/// result afterwards. Kinematic and static bodies belong to the game: it writes their state and
/// the world only reports contacts.
/// </para>
/// <para>
/// The world does not own a clock. The host drives it from the fixed-step phase, so the same world
/// can be stepped at 60 or 120 Hz and a test can step it by hand.
/// </para>
/// </remarks>
public interface IPhysicsWorld
{
    /// <summary>Features this world implements; the conformance suite respects them.</summary>
    PhysicsCapabilities Capabilities { get; }

    /// <summary>Acceleration applied to dynamic bodies, in units per second squared.</summary>
    Vector2 Gravity { get; set; }

    /// <summary>Number of live bodies.</summary>
    int BodyCount { get; }

    /// <summary>Number of live joints.</summary>
    int JointCount { get; }

    /// <summary>Creates a body and returns its handle.</summary>
    /// <param name="desc">Body description.</param>
    /// <returns>The new handle.</returns>
    /// <exception cref="ArgumentException">The shape or a coefficient is invalid.</exception>
    /// <exception cref="NotSupportedException">The shape kind is not in <see cref="Capabilities"/>.</exception>
    BodyHandle CreateBody(in BodyDesc desc);

    /// <summary>Destroys a body and the joints connected to it.</summary>
    /// <param name="body">Handle returned by <see cref="CreateBody"/>.</param>
    /// <exception cref="InvalidOperationException">The handle is stale.</exception>
    void DestroyBody(BodyHandle body);

    /// <summary>True when the handle refers to a live body of this world.</summary>
    /// <param name="body">Handle to check.</param>
    /// <returns>Liveness.</returns>
    bool IsAlive(BodyHandle body);

    /// <summary>Returns the state of a body, including the pose at the start of the last step.</summary>
    /// <param name="body">Live handle.</param>
    /// <returns>The state.</returns>
    /// <exception cref="InvalidOperationException">The handle is stale.</exception>
    BodyState GetState(BodyHandle body);

    /// <summary>
    /// Teleports a body and sets its velocity. The previous pose is reset to the new one, so an
    /// interpolation right after a teleport does not sweep the body across the world.
    /// </summary>
    /// <param name="body">Live handle.</param>
    /// <param name="state">New state; only position, rotation and velocities are used.</param>
    /// <exception cref="InvalidOperationException">The handle is stale.</exception>
    void SetState(BodyHandle body, in BodyState state);

    /// <summary>Advances the simulation by one fixed step.</summary>
    /// <param name="delta">Step length in seconds; must be positive.</param>
    /// <exception cref="ArgumentOutOfRangeException">The step is not positive.</exception>
    void Step(float delta);

    /// <summary>
    /// Contacts produced by the last <see cref="Step"/>. Read them on the next tick: the span is
    /// valid until the next step.
    /// </summary>
    ReadOnlySpan<ContactEvent> Contacts { get; }

    /// <summary>Casts a ray and reports the closest body.</summary>
    /// <param name="origin">Ray origin in world units.</param>
    /// <param name="direction">Ray direction; normalized before use.</param>
    /// <param name="maxDistance">Maximum distance; must be positive.</param>
    /// <param name="hit">Closest hit when the method returns true.</param>
    /// <param name="mask">Only bodies whose category intersects the mask are tested.</param>
    /// <returns>True when something was hit.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The distance is not positive or the direction is zero.</exception>
    bool Raycast(Vector2 origin, Vector2 direction, float maxDistance, out RaycastHit hit, uint mask = uint.MaxValue);

    /// <summary>Creates a joint between two live bodies.</summary>
    /// <param name="desc">Joint description.</param>
    /// <returns>The new handle.</returns>
    /// <exception cref="NotSupportedException">Joints are not in <see cref="Capabilities"/>.</exception>
    /// <exception cref="InvalidOperationException">A body handle is stale.</exception>
    JointHandle CreateJoint(in JointDesc desc);

    /// <summary>Destroys a joint.</summary>
    /// <param name="joint">Handle returned by <see cref="CreateJoint"/>.</param>
    /// <exception cref="InvalidOperationException">The handle is stale.</exception>
    void DestroyJoint(JointHandle joint);
}
