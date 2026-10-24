using System.Numerics;
using System.Runtime.InteropServices;
using nkast.Aether.Physics2D.Dynamics;
using nkast.Aether.Physics2D.Dynamics.Contacts;
using nkast.Aether.Physics2D.Dynamics.Joints;
using OpenEngine.Contracts.Physics;
using AetherBodyType = nkast.Aether.Physics2D.Dynamics.BodyType;
using AetherVector2 = nkast.Aether.Physics2D.Common.Vector2;
using EngineBodyType = OpenEngine.Contracts.Physics.BodyType;

namespace OpenEngine.Physics;

/// <summary>
/// <see cref="IPhysicsWorld"/> over Aether.Physics2D: rotation, circles, joints and sensors on top
/// of a full impulse solver, behind the engine's own vocabulary.
/// </summary>
/// <remarks>
/// <para>
/// The adapter owns handle bookkeeping (slots with generations, like the minimal world), the
/// previous pose for interpolation and contact events; Aether owns the simulation. Lengths cross
/// the boundary through <see cref="AetherConvert"/>: Aether runs in metres behind a 32 px/m scale.
/// Per-body gravity scale has no Aether counterpart in this version: zero becomes
/// <c>IgnoreGravity</c>, and any other value is integrated by hand before the step.
/// </para>
/// <para>
/// Contact begins are deferred: Aether fires its begin callback as soon as the fat AABBs overlap,
/// before the shapes touch. The callback only marks the pair, and after the step the adapter walks
/// the contact ring and emits the event for pairs the solver reports as touching.
/// </para>
/// <para>
/// This is the second implementation of the same contract: it passes the shared conformance suite
/// without suite changes, which is the evidence that <see cref="IPhysicsWorld"/> does not leak
/// Aether types (ADR-09, ADR-12).
/// </para>
/// </remarks>
public sealed class AetherPhysicsWorld : IPhysicsWorld
{
    private const float Epsilon = 1e-6f;

    private static readonly PhysicsCapabilities WorldCapabilities = new(
        SupportsRotation: true,
        SupportsJoints: true,
        SupportsCircles: true,
        SupportsSensors: true,
        SupportsRaycast: true);

    private readonly World _world;
    private readonly List<ContactEvent> _events = [];
    private readonly HashSet<ulong> _activePairs = [];
    private readonly HashSet<ulong> _pendingPairs = [];

    private BodyRecord[] _bodies = new BodyRecord[16];
    private JointRecord[] _joints = new JointRecord[4];
    private readonly Stack<int> _freeBodySlots = [];
    private readonly Stack<int> _freeJointSlots = [];
    private int _bodySlotCount;
    private int _jointSlotCount;
    private int _aliveBodies;
    private int _aliveJoints;

    /// <summary>Creates an empty world.</summary>
    /// <param name="gravity">Acceleration in engine units per second squared; defaults to 980 downwards.</param>
    public AetherPhysicsWorld(Vector2? gravity = null)
    {
        _world = new World(AetherConvert.ToAetherLength(gravity ?? new Vector2(0f, 980f)));
        _world.ContactManager.BeginContact = OnBeginContact;
        _world.ContactManager.EndContact = OnEndContact;
    }

    /// <inheritdoc />
    public PhysicsCapabilities Capabilities => WorldCapabilities;

    /// <inheritdoc />
    public Vector2 Gravity
    {
        get => AetherConvert.ToEngineLength(_world.Gravity);
        set => _world.Gravity = AetherConvert.ToAetherLength(value);
    }

    /// <inheritdoc />
    public int BodyCount => _aliveBodies;

    /// <inheritdoc />
    public int JointCount => _aliveJoints;

    /// <inheritdoc />
    public ReadOnlySpan<ContactEvent> Contacts => CollectionsMarshal.AsSpan(_events);

    /// <inheritdoc />
    public BodyHandle CreateBody(in BodyDesc desc)
    {
        Validate(in desc);

        var position = AetherConvert.ToAetherLength(desc.Position);
        var body = desc.Shape.Kind == ShapeKind.Box
            ? _world.CreateRectangle(
                AetherConvert.ToAetherLength(desc.Shape.HalfExtents.X * 2f),
                AetherConvert.ToAetherLength(desc.Shape.HalfExtents.Y * 2f),
                desc.Density,
                position,
                desc.Rotation,
                AetherConvert.ToAether(desc.Type))
            : _world.CreateCircle(
                AetherConvert.ToAetherLength(desc.Shape.Radius),
                desc.Density,
                position,
                AetherConvert.ToAether(desc.Type));

        var fixture = body.FixtureList[0];
        fixture.Friction = desc.Friction;
        fixture.Restitution = desc.Restitution;
        fixture.IsSensor = desc.IsSensor;
        fixture.CollisionCategories = AetherConvert.ToCategory(desc.Category);
        fixture.CollidesWith = AetherConvert.ToCategory(desc.CollisionMask);
        body.LinearVelocity = AetherConvert.ToAetherLength(desc.Velocity);
        body.AngularVelocity = desc.AngularVelocity;
        if (desc.Type == EngineBodyType.Dynamic && desc.GravityScale != 1f)
        {
            // Aether has no per-body gravity scale; scale 0 is a flag, any other value is
            // integrated by hand right before the step.
            body.IgnoreGravity = true;
        }

        int index;
        if (_freeBodySlots.Count > 0)
        {
            index = _freeBodySlots.Pop();
        }
        else
        {
            index = _bodySlotCount++;
            EnsureBodyCapacity();
        }

        ref var slot = ref _bodies[index];
        slot.Body = body;
        slot.Alive = true;
        slot.Shape = desc.Shape;
        slot.PreviousPosition = desc.Position;
        slot.PreviousRotation = desc.Rotation;
        slot.PreviousVelocity = desc.Velocity;
        slot.GravityScale = desc.GravityScale;
        _aliveBodies++;

        var handle = new BodyHandle(index, (int)slot.Generation);
        body.Tag = handle;
        return handle;
    }

    /// <inheritdoc />
    public void DestroyBody(BodyHandle body)
    {
        var index = Resolve(body);

        // Aether removes the joints attached to the body; drop them from our table too.
        for (var i = 0; i < _jointSlotCount; i++)
        {
            ref var joint = ref _joints[i];
            if (joint.Alive && (joint.BodyA == index || joint.BodyB == index))
            {
                joint.Joint = null;
                joint.Alive = false;
                joint.Generation++;
                _aliveJoints--;
                _freeJointSlots.Push(i);
            }
        }

        RemovePairKeysOf(index);
        _world.Remove(_bodies[index].Body!);
        ref var slot = ref _bodies[index];
        slot.Body = null;
        slot.Alive = false;
        slot.Generation++;
        _freeBodySlots.Push(index);
        _aliveBodies--;
    }

    /// <inheritdoc />
    public bool IsAlive(BodyHandle body) =>
        body.IsValid
        && body.Id < _bodySlotCount
        && _bodies[body.Id].Alive
        && (int)_bodies[body.Id].Generation == body.Generation;

    /// <inheritdoc />
    public BodyState GetState(BodyHandle body)
    {
        var index = Resolve(body);
        ref var slot = ref _bodies[index];
        var aether = slot.Body!;

        return new BodyState(
            AetherConvert.ToEngineLength(aether.Position),
            aether.Rotation,
            AetherConvert.ToEngineLength(aether.LinearVelocity),
            aether.AngularVelocity,
            slot.PreviousPosition,
            slot.PreviousRotation);
    }

    /// <inheritdoc />
    public void SetState(BodyHandle body, in BodyState state)
    {
        var index = Resolve(body);
        ref var slot = ref _bodies[index];
        var aether = slot.Body!;

        var position = AetherConvert.ToAetherLength(state.Position);
        aether.SetTransformIgnoreContacts(ref position, state.Rotation);
        aether.LinearVelocity = AetherConvert.ToAetherLength(state.Velocity);
        aether.AngularVelocity = state.AngularVelocity;
        aether.Awake = true;

        slot.PreviousPosition = state.Position;
        slot.PreviousRotation = state.Rotation;
        slot.PreviousVelocity = state.Velocity;
    }

    /// <inheritdoc />
    public void Step(float delta)
    {
        if (!(delta > 0f) || float.IsInfinity(delta))
        {
            throw new ArgumentOutOfRangeException(nameof(delta), delta, "The step must be a positive finite number.");
        }

        _events.Clear();
        var gravity = _world.Gravity;
        for (var index = 0; index < _bodySlotCount; index++)
        {
            ref var slot = ref _bodies[index];
            if (!slot.Alive)
            {
                continue;
            }

            var body = slot.Body!;
            slot.PreviousPosition = AetherConvert.ToEngineLength(body.Position);
            slot.PreviousRotation = body.Rotation;
            slot.PreviousVelocity = AetherConvert.ToEngineLength(body.LinearVelocity);
            if (slot.GravityScale != 0f
                && slot.GravityScale != 1f
                && body.BodyType == AetherBodyType.Dynamic
                && body.Awake)
            {
                // Gravity is disabled on this body; add the scaled share by hand, exactly the way
                // the solver would integrate it. Both sides are already in Aether units.
                var scaled = gravity * (slot.GravityScale * delta);
                body.LinearVelocity += scaled;
            }
        }

        _world.Step(delta);
        FlushPendingBegins(delta);
    }

    /// <inheritdoc />
    public bool Raycast(Vector2 origin, Vector2 direction, float maxDistance, out RaycastHit hit, uint mask = uint.MaxValue)
    {
        if (!(maxDistance > 0f) || float.IsInfinity(maxDistance))
        {
            throw new ArgumentOutOfRangeException(nameof(maxDistance), maxDistance, "The distance must be a positive finite number.");
        }

        var lengthSquared = direction.LengthSquared();
        if (lengthSquared < Epsilon)
        {
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "The direction must be non-zero.");
        }

        var unit = direction / System.MathF.Sqrt(lengthSquared);
        var from = AetherConvert.ToAetherLength(origin);
        var to = AetherConvert.ToAetherLength(origin + (unit * maxDistance));

        var found = false;
        var bestFraction = 1f;
        var bestPoint = default(AetherVector2);
        var bestNormal = default(AetherVector2);
        BodyHandle bestBody = BodyHandle.Invalid;

        _world.RayCast(
            (fixture, point, normal, fraction) =>
            {
                if (((uint)fixture.CollisionCategories & mask) == 0)
                {
                    return -1f;
                }

                if (fraction < bestFraction)
                {
                    found = true;
                    bestFraction = fraction;
                    bestPoint = point;
                    bestNormal = normal;
                    bestBody = (BodyHandle)fixture.Body.Tag!;
                }

                return fraction;
            },
            from,
            to);

        if (!found)
        {
            hit = default;
            return false;
        }

        hit = new RaycastHit(
            bestBody,
            AetherConvert.ToEngineLength(bestPoint),
            new Vector2(bestNormal.X, bestNormal.Y),
            bestFraction * maxDistance);
        return true;
    }

    /// <inheritdoc />
    public JointHandle CreateJoint(in JointDesc desc)
    {
        var indexA = Resolve(desc.BodyA);
        var indexB = Resolve(desc.BodyB);
        if (indexA == indexB)
        {
            throw new ArgumentException("A joint needs two distinct bodies.", nameof(desc));
        }

        var bodyA = _bodies[indexA].Body!;
        var bodyB = _bodies[indexB].Body!;

        Joint joint = desc.Kind switch
        {
            JointKind.Distance => CreateDistanceJoint(desc, bodyA, bodyB),
            JointKind.Revolute => CreateRevoluteJoint(desc, bodyA, bodyB),
            _ => throw new ArgumentException($"Unknown joint kind '{desc.Kind}'.", nameof(desc)),
        };
        joint.CollideConnected = desc.CollideConnected;

        int index;
        if (_freeJointSlots.Count > 0)
        {
            index = _freeJointSlots.Pop();
        }
        else
        {
            index = _jointSlotCount++;
            EnsureJointCapacity();
        }

        ref var slot = ref _joints[index];
        slot.Joint = joint;
        slot.Alive = true;
        slot.BodyA = indexA;
        slot.BodyB = indexB;
        _aliveJoints++;

        return new JointHandle(index, (int)slot.Generation);
    }

    /// <inheritdoc />
    public void DestroyJoint(JointHandle joint)
    {
        var index = ResolveJoint(joint);

        _world.Remove(_joints[index].Joint!);
        ref var slot = ref _joints[index];
        slot.Joint = null;
        slot.Alive = false;
        slot.Generation++;
        _freeJointSlots.Push(index);
        _aliveJoints--;
    }

    private static DistanceJoint CreateDistanceJoint(in JointDesc desc, Body bodyA, Body bodyB)
    {
        if (desc.MinLength > 0f || desc.MaxLength > 0f)
        {
            throw new NotSupportedException(
                "The Aether adapter keeps a single distance; min/max joint ranges are not supported.");
        }

        var anchorA = bodyA.GetWorldPoint(AetherConvert.ToAetherLength(desc.LocalAnchorA));
        var anchorB = bodyB.GetWorldPoint(AetherConvert.ToAetherLength(desc.LocalAnchorB));
        var joint = JointFactory.CreateDistanceJoint(
            bodyA.World, bodyA, bodyB, anchorA, anchorB, useWorldCoordinates: true);
        if (desc.Length > 0f)
        {
            joint.Length = AetherConvert.ToAetherLength(desc.Length);
        }

        return joint;
    }

    private static RevoluteJoint CreateRevoluteJoint(in JointDesc desc, Body bodyA, Body bodyB)
    {
        var anchorA = bodyA.GetWorldPoint(AetherConvert.ToAetherLength(desc.LocalAnchorA));
        var anchorB = bodyB.GetWorldPoint(AetherConvert.ToAetherLength(desc.LocalAnchorB));
        return JointFactory.CreateRevoluteJoint(
            bodyA.World, bodyA, bodyB, anchorA, anchorB, useWorldCoordinates: true);
    }

    private bool OnBeginContact(Contact contact)
    {
        // Aether fires this as soon as the fat AABBs overlap, before the shapes touch; the event
        // itself is emitted after the step, in FlushPendingBegins, once the pair is touching.
        if (TryPairHandles(contact, out var handleA, out var handleB))
        {
            _pendingPairs.Add(PairKey(handleA.Id, handleB.Id));
        }

        return true;
    }

    private void OnEndContact(Contact contact)
    {
        if (!TryPairHandles(contact, out var handleA, out var handleB))
        {
            return;
        }

        var key = PairKey(handleA.Id, handleB.Id);
        if (_activePairs.Remove(key))
        {
            _events.Add(new ContactEvent(
                handleA,
                handleB,
                Vector2.Zero,
                Vector2.Zero,
                0f,
                contact.FixtureA.IsSensor || contact.FixtureB.IsSensor,
                isBegin: false));
        }
        else
        {
            // The pair dissolved before it ever touched; no begin was emitted for it.
            _pendingPairs.Remove(key);
        }
    }

    /// <summary>
    /// Emits the deferred begin events: every pair marked by the begin callback that the solver
    /// reports as touching gets one event with the geometry of the entry into the contact.
    /// </summary>
    private void FlushPendingBegins(float delta)
    {
        if (_pendingPairs.Count == 0)
        {
            return;
        }

        // The contact list is a ring: ContactList is the sentinel head, so walk from its Next and
        // stop when the walk comes back to it.
        var head = _world.ContactList;
        var node = head.Next;
        while (node is not null && node != head)
        {
            EmitBeginIfPending(node, delta);
            node = node.Next;
        }
    }

    private void EmitBeginIfPending(Contact contact, float delta)
    {
        var fixtureA = contact.FixtureA;
        var fixtureB = contact.FixtureB;
        if (fixtureA is null || fixtureB is null || !contact.IsTouching)
        {
            return;
        }

        if (!TryPairHandles(contact, out var handleA, out var handleB))
        {
            return;
        }

        var key = PairKey(handleA.Id, handleB.Id);
        if (!_pendingPairs.Remove(key) || !_activePairs.Add(key))
        {
            return;
        }

        contact.GetWorldManifold(out var manifoldNormal, out var points);
        var normal = new Vector2(manifoldNormal.X, manifoldNormal.Y);

        // Aether touches through polygon skins before the outlines meet, and by the time this
        // runs the solver has already separated the pair. Measure the penetration from the poses
        // the bodies would have reached this step without the solver.
        var slotA = _bodies[handleA.Id];
        var slotB = _bodies[handleB.Id];
        var entryA = slotA.PreviousPosition + (slotA.PreviousVelocity * delta);
        var entryB = slotB.PreviousPosition + (slotB.PreviousVelocity * delta);
        var separation = Vector2.Dot(entryB - entryA, normal)
            - ExtentAlong(slotA.Shape, normal)
            - ExtentAlong(slotB.Shape, normal);

        _events.Add(new ContactEvent(
            handleA,
            handleB,
            normal,
            AetherConvert.ToEngineLength(points[0]),
            System.MathF.Max(0f, -separation),
            fixtureA.IsSensor || fixtureB.IsSensor,
            isBegin: true));
    }

    private static bool TryPairHandles(Contact contact, out BodyHandle handleA, out BodyHandle handleB)
    {
        handleA = BodyHandle.Invalid;
        handleB = BodyHandle.Invalid;
        if (contact.FixtureA?.Body?.Tag is not BodyHandle a || contact.FixtureB?.Body?.Tag is not BodyHandle b)
        {
            return false;
        }

        handleA = a;
        handleB = b;
        return true;
    }

    private void RemovePairKeysOf(int index)
    {
        RemovePairKeysContaining(_activePairs, index);
        RemovePairKeysContaining(_pendingPairs, index);
    }

    private static void RemovePairKeysContaining(HashSet<ulong> pairs, int index)
    {
        if (pairs.Count == 0)
        {
            return;
        }

        List<ulong>? stale = null;
        foreach (var key in pairs)
        {
            var first = (int)(key >> 32);
            var second = (int)(uint)key;
            if (first == index || second == index)
            {
                (stale ??= []).Add(key);
            }
        }

        if (stale is not null)
        {
            foreach (var key in stale)
            {
                pairs.Remove(key);
            }
        }
    }

    private static ulong PairKey(int a, int b) => a < b
        ? ((ulong)(uint)a << 32) | (uint)b
        : ((ulong)(uint)b << 32) | (uint)a;

    /// <summary>How far a shape reaches from its centre along a unit direction.</summary>
    private static float ExtentAlong(ShapeDesc shape, Vector2 direction) => shape.Kind == ShapeKind.Box
        ? (System.MathF.Abs(shape.HalfExtents.X * direction.X) + System.MathF.Abs(shape.HalfExtents.Y * direction.Y))
        : shape.Radius;

    private static void Validate(in BodyDesc desc)
    {
        if (desc.Shape.Kind == ShapeKind.Box && (!(desc.Shape.HalfExtents.X > 0f) || !(desc.Shape.HalfExtents.Y > 0f)))
        {
            throw new ArgumentException("Box half extents must be positive.", nameof(desc));
        }

        if (desc.Shape.Kind == ShapeKind.Circle && !(desc.Shape.Radius > 0f))
        {
            throw new ArgumentException("The radius must be positive.", nameof(desc));
        }

        if (!(desc.Density > 0f))
        {
            throw new ArgumentException("Density must be positive.", nameof(desc));
        }

        if (desc.Restitution is < 0f or > 1f)
        {
            throw new ArgumentException("Restitution must be within [0, 1].", nameof(desc));
        }

        if (desc.Friction < 0f)
        {
            throw new ArgumentException("Friction must not be negative.", nameof(desc));
        }

        if (!float.IsFinite(desc.GravityScale)
            || !float.IsFinite(desc.Position.X) || !float.IsFinite(desc.Position.Y)
            || !float.IsFinite(desc.Velocity.X) || !float.IsFinite(desc.Velocity.Y)
            || !float.IsFinite(desc.Rotation) || !float.IsFinite(desc.AngularVelocity))
        {
            throw new ArgumentException("Body values must be finite.", nameof(desc));
        }
    }

    private int Resolve(BodyHandle handle)
    {
        if (!handle.IsValid || handle.Id >= _bodySlotCount)
        {
            throw new InvalidOperationException($"{handle} is not a body of this world.");
        }

        ref var slot = ref _bodies[handle.Id];
        if (!slot.Alive || (int)slot.Generation != handle.Generation)
        {
            throw new InvalidOperationException($"{handle} is stale: the slot was destroyed or reused.");
        }

        return handle.Id;
    }

    private int ResolveJoint(JointHandle handle)
    {
        if (!handle.IsValid || handle.Id >= _jointSlotCount)
        {
            throw new InvalidOperationException($"{handle} is not a joint of this world.");
        }

        ref var slot = ref _joints[handle.Id];
        if (!slot.Alive || (int)slot.Generation != handle.Generation)
        {
            throw new InvalidOperationException($"{handle} is stale: the slot was destroyed or reused.");
        }

        return handle.Id;
    }

    private void EnsureBodyCapacity()
    {
        if (_bodySlotCount <= _bodies.Length)
        {
            return;
        }

        Array.Resize(ref _bodies, _bodies.Length * 2);
    }

    private void EnsureJointCapacity()
    {
        if (_jointSlotCount <= _joints.Length)
        {
            return;
        }

        Array.Resize(ref _joints, _joints.Length * 2);
    }

    private struct BodyRecord
    {
        public Body? Body;
        public bool Alive;
        public uint Generation;
        public ShapeDesc Shape;
        public Vector2 PreviousPosition;
        public float PreviousRotation;
        public Vector2 PreviousVelocity;
        public float GravityScale;
    }

    private struct JointRecord
    {
        public Joint? Joint;
        public bool Alive;
        public uint Generation;
        public int BodyA;
        public int BodyB;
    }
}
