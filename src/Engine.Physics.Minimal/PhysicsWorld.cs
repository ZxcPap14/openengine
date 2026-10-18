using System.Numerics;
using System.Runtime.InteropServices;
using OpenEngine.Contracts.Physics;
using OpenEngine.Physics.Minimal.Internal;

namespace OpenEngine.Physics.Minimal;

/// <summary>
/// A small, deterministic 2D physics world: axis-aligned boxes, static/kinematic/dynamic bodies,
/// sensors, contact events, layer masks and a box ray cast. No rotation, circles or joints; those
/// are declared missing through <see cref="Capabilities"/>.
/// </summary>
/// <remarks>
/// <para>
/// Broadphase is a sweep and prune along X over bodies sorted by their left edge; contacts are
/// solved with a few Gauss-Seidel iterations. There is no randomness and no sleeping, so two
/// identically built worlds produce identical state after the same steps.
/// </para>
/// <para>
/// The implementation is a correctness reference for <see cref="IPhysicsWorld"/>, not a full
/// engine: a platformer needs boxes, gravity, sensors and a ray for ground checks, and that is
/// exactly the subset implemented here.
/// </para>
/// </remarks>
public sealed class PhysicsWorld : IPhysicsWorld
{
    private const int SolverIterations = 4;
    private const float PenetrationSlop = 0.001f;
    private const float CorrectionPercent = 0.6f;
    private const float Epsilon = 1e-6f;

    private static readonly PhysicsCapabilities WorldCapabilities =
        new(SupportsRotation: false, SupportsJoints: false, SupportsCircles: false, SupportsSensors: true, SupportsRaycast: true);

    private readonly List<ContactEvent> _events = [];
    private readonly List<Contact> _contacts = [];
    private List<ulong> _activeKeys = [];
    private List<ulong> _currentKeys = [];
    private HashSet<ulong> _activeSet = [];
    private HashSet<ulong> _currentSet = [];
    private readonly Stack<int> _freeSlots = [];

    private Body[] _bodies = new Body[16];
    private int[] _order = new int[16];
    private float[] _keys = new float[16];
    private int _slotCount;
    private int _aliveCount;

    /// <summary>Creates an empty world.</summary>
    /// <param name="gravity">Acceleration applied to dynamic bodies; defaults to 980 units/sВІ.</param>
    public PhysicsWorld(Vector2? gravity = null) => Gravity = gravity ?? new Vector2(0f, 980f);

    /// <inheritdoc />
    public PhysicsCapabilities Capabilities => WorldCapabilities;

    /// <inheritdoc />
    public Vector2 Gravity { get; set; }

    /// <inheritdoc />
    public int BodyCount => _aliveCount;

    /// <inheritdoc />
    public int JointCount => 0;

    /// <inheritdoc />
    public ReadOnlySpan<ContactEvent> Contacts => CollectionsMarshal.AsSpan(_events);

    /// <inheritdoc />
    public BodyHandle CreateBody(in BodyDesc desc)
    {
        Validate(desc);

        int index;
        if (_freeSlots.Count > 0)
        {
            index = _freeSlots.Pop();
        }
        else
        {
            index = _slotCount++;
            EnsureSlotCapacity();
        }

        var halfExtents = desc.Shape.Kind == ShapeKind.Box ? desc.Shape.HalfExtents : new Vector2(desc.Shape.Radius);
        var inverseMass = 0f;
        if (desc.Type == BodyType.Dynamic)
        {
            var area = 4f * halfExtents.X * halfExtents.Y;
            inverseMass = 1f / (desc.Density * area);
        }

        ref var body = ref _bodies[index];
        body.Desc = desc;
        body.Alive = true;
        body.InvMass = inverseMass;
        body.HalfExtents = halfExtents;
        body.Position = desc.Position;
        body.Velocity = desc.Velocity;
        body.Rotation = desc.Rotation;
        body.AngularVelocity = desc.AngularVelocity;
        body.PreviousPosition = desc.Position;
        body.PreviousRotation = desc.Rotation;
        _aliveCount++;

        return new BodyHandle(index, body.Generation);
    }

    /// <inheritdoc />
    public void DestroyBody(BodyHandle body)
    {
        var index = Resolve(body);

        _activeKeys.RemoveAll(key => ContainsSlot(key, index));
        _currentKeys.RemoveAll(key => ContainsSlot(key, index));
        Rebuild(_activeKeys, _activeSet);
        Rebuild(_currentKeys, _currentSet);
        _contacts.RemoveAll(contact => contact.A == index || contact.B == index);

        ref var slot = ref _bodies[index];
        slot.Alive = false;
        slot.Generation++;
        _freeSlots.Push(index);
        _aliveCount--;
    }

    /// <inheritdoc />
    public bool IsAlive(BodyHandle body) =>
        body.IsValid
        && body.Id < _slotCount
        && _bodies[body.Id].Alive
        && _bodies[body.Id].Generation == body.Generation;

    /// <inheritdoc />
    public BodyState GetState(BodyHandle body)
    {
        var index = Resolve(body);
        ref var slot = ref _bodies[index];

        return new BodyState(
            slot.Position,
            slot.Rotation,
            slot.Velocity,
            slot.AngularVelocity,
            slot.PreviousPosition,
            slot.PreviousRotation);
    }

    /// <inheritdoc />
    public void SetState(BodyHandle body, in BodyState state)
    {
        var index = Resolve(body);
        ref var slot = ref _bodies[index];

        slot.Position = state.Position;
        slot.Rotation = state.Rotation;
        slot.Velocity = state.Velocity;
        slot.AngularVelocity = state.AngularVelocity;
        slot.PreviousPosition = state.Position;
        slot.PreviousRotation = state.Rotation;
    }

    /// <inheritdoc />
    public void Step(float delta)
    {
        if (!(delta > 0f) || float.IsInfinity(delta))
        {
            throw new ArgumentOutOfRangeException(nameof(delta), delta, "The step must be a positive finite number.");
        }

        _events.Clear();
        Integrate(delta);

        var count = FillOrder();
        CollectContacts(count);
        QueueEndEvents();
        Solve();
        SwapPairBuffers();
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
        var found = false;
        var nearest = maxDistance;
        hit = default;

        for (var index = 0; index < _slotCount; index++)
        {
            ref var body = ref _bodies[index];
            if (!body.Alive || (body.Desc.Category & mask) == 0)
            {
                continue;
            }

            if (!BoxMath.Raycast(origin, unit, maxDistance, body.Position, body.HalfExtents, out var distance, out var normal, out var point))
            {
                continue;
            }

            if (found && distance >= nearest)
            {
                continue;
            }

            found = true;
            nearest = distance;
            hit = new RaycastHit(new BodyHandle(index, body.Generation), point, normal, distance);
        }

        return found;
    }

    /// <inheritdoc />
    public JointHandle CreateJoint(in JointDesc desc)
    {
        _ = desc;
        throw new NotSupportedException("The minimal physics world implements no joints; see Capabilities.");
    }

    /// <inheritdoc />
    public void DestroyJoint(JointHandle joint)
    {
        _ = joint;
        throw new NotSupportedException("The minimal physics world implements no joints; see Capabilities.");
    }

    private static bool MasksAllow(in BodyDesc a, in BodyDesc b) =>
        (a.CollisionMask & b.Category) != 0 && (b.CollisionMask & a.Category) != 0;

    private static ulong PairKey(int first, int second)
    {
        var low = first < second ? first : second;
        var high = first < second ? second : first;
        return ((ulong)(uint)low << 32) | (uint)high;
    }

    private static bool ContainsSlot(ulong key, int slot) =>
        (int)(key >> 32) == slot || (int)(uint)key == slot;

    private static void Rebuild(List<ulong> keys, HashSet<ulong> set)
    {
        set.Clear();
        foreach (var key in keys)
        {
            set.Add(key);
        }
    }

    private static void Validate(in BodyDesc desc)
    {
        if (desc.Shape.Kind == ShapeKind.Circle)
        {
            throw new NotSupportedException("The minimal physics world supports box shapes only; see Capabilities.");
        }

        if (!(desc.Shape.HalfExtents.X > 0f) || !(desc.Shape.HalfExtents.Y > 0f))
        {
            throw new ArgumentException("Box half extents must be positive.", nameof(desc));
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

        if (!float.IsFinite(desc.GravityScale) || !float.IsFinite(desc.Velocity.X) || !float.IsFinite(desc.Velocity.Y))
        {
            throw new ArgumentException("Body values must be finite.", nameof(desc));
        }
    }

    private int Resolve(BodyHandle handle)
    {
        if (!handle.IsValid || handle.Id >= _slotCount)
        {
            throw new InvalidOperationException($"{handle} is not a body of this world.");
        }

        ref var body = ref _bodies[handle.Id];
        if (!body.Alive || body.Generation != handle.Generation)
        {
            throw new InvalidOperationException($"{handle} is stale: the slot was destroyed or reused.");
        }

        return handle.Id;
    }

    private BodyHandle HandleOf(int index) => new(index, _bodies[index].Generation);

    private void Integrate(float delta)
    {
        var gravity = Gravity;
        for (var index = 0; index < _slotCount; index++)
        {
            ref var body = ref _bodies[index];
            if (!body.Alive)
            {
                continue;
            }

            body.PreviousPosition = body.Position;
            body.PreviousRotation = body.Rotation;

            if (body.Desc.Type == BodyType.Dynamic)
            {
                body.Velocity += gravity * (body.Desc.GravityScale * delta);
                body.Position += body.Velocity * delta;
            }
            else if (body.Desc.Type == BodyType.Kinematic)
            {
                body.Position += body.Velocity * delta;
            }
        }
    }

    private int FillOrder()
    {
        var count = 0;
        for (var index = 0; index < _slotCount; index++)
        {
            ref var body = ref _bodies[index];
            if (!body.Alive)
            {
                continue;
            }

            _order[count] = index;
            _keys[count] = body.Position.X - body.HalfExtents.X;
            count++;
        }

        if (count > 1)
        {
            Array.Sort(_keys, _order, 0, count);
        }

        return count;
    }

    private void CollectContacts(int count)
    {
        _contacts.Clear();
        _currentKeys.Clear();
        _currentSet.Clear();

        for (var i = 0; i < count; i++)
        {
            var indexA = _order[i];
            ref var a = ref _bodies[indexA];
            var maxX = a.Position.X + a.HalfExtents.X;
            var minY = a.Position.Y - a.HalfExtents.Y;
            var maxY = a.Position.Y + a.HalfExtents.Y;

            for (var j = i + 1; j < count; j++)
            {
                var indexB = _order[j];
                ref var b = ref _bodies[indexB];
                if (b.Position.X - b.HalfExtents.X > maxX)
                {
                    break;
                }

                if (b.Position.Y - b.HalfExtents.Y > maxY || b.Position.Y + b.HalfExtents.Y < minY)
                {
                    continue;
                }

                if (!MasksAllow(in a.Desc, in b.Desc))
                {
                    continue;
                }

                if (!BoxMath.TryContact(a.Position, a.HalfExtents, b.Position, b.HalfExtents, out var shape))
                {
                    continue;
                }

                var isSensor = a.Desc.IsSensor || b.Desc.IsSensor;
                if (!isSensor && a.InvMass + b.InvMass <= 0f)
                {
                    continue;
                }

                var key = PairKey(indexA, indexB);
                _currentKeys.Add(key);
                _currentSet.Add(key);
                _contacts.Add(new Contact(indexA, indexB, shape, isSensor));

                if (!_activeSet.Contains(key))
                {
                    _events.Add(new ContactEvent(
                        HandleOf(indexA),
                        HandleOf(indexB),
                        shape.Normal,
                        shape.Point,
                        shape.Penetration,
                        isSensor,
                        isBegin: true));
                }
            }
        }
    }

    private void QueueEndEvents()
    {
        foreach (var key in _activeKeys)
        {
            if (_currentSet.Contains(key))
            {
                continue;
            }

            var first = (int)(key >> 32);
            var second = (int)(uint)key;
            var isSensor = _bodies[first].Desc.IsSensor || _bodies[second].Desc.IsSensor;
            _events.Add(new ContactEvent(
                HandleOf(first),
                HandleOf(second),
                Vector2.Zero,
                Vector2.Zero,
                0f,
                isSensor,
                isBegin: false));
        }
    }

    private void Solve()
    {
        for (var iteration = 0; iteration < SolverIterations; iteration++)
        {
            foreach (var contact in _contacts)
            {
                if (contact.IsSensor)
                {
                    continue;
                }

                ref var a = ref _bodies[contact.A];
                ref var b = ref _bodies[contact.B];
                var inverseMassSum = a.InvMass + b.InvMass;
                if (inverseMassSum <= 0f)
                {
                    continue;
                }

                if (!BoxMath.TryContact(a.Position, a.HalfExtents, b.Position, b.HalfExtents, out var shape))
                {
                    continue;
                }

                var correction = System.MathF.Max(shape.Penetration - PenetrationSlop, 0f) * CorrectionPercent / inverseMassSum;
                a.Position -= shape.Normal * (correction * a.InvMass);
                b.Position += shape.Normal * (correction * b.InvMass);

                var relative = b.Velocity - a.Velocity;
                var normalVelocity = Vector2.Dot(relative, shape.Normal);
                if (normalVelocity >= 0f)
                {
                    continue;
                }

                var restitution = System.MathF.Min(a.Desc.Restitution, b.Desc.Restitution);
                var impulse = -(1f + restitution) * normalVelocity / inverseMassSum;
                a.Velocity -= shape.Normal * (impulse * a.InvMass);
                b.Velocity += shape.Normal * (impulse * b.InvMass);

                var tangentVelocity = relative - (shape.Normal * normalVelocity);
                var tangentSpeedSquared = tangentVelocity.LengthSquared();
                if (tangentSpeedSquared <= Epsilon)
                {
                    continue;
                }

                var tangent = tangentVelocity / System.MathF.Sqrt(tangentSpeedSquared);
                var tangentImpulse = -Vector2.Dot(relative, tangent) / inverseMassSum;
                var maxFriction = System.MathF.Sqrt(a.Desc.Friction * b.Desc.Friction) * impulse;
                tangentImpulse = System.Math.Clamp(tangentImpulse, -maxFriction, maxFriction);
                a.Velocity -= tangent * (tangentImpulse * a.InvMass);
                b.Velocity += tangent * (tangentImpulse * b.InvMass);
            }
        }
    }

    private void SwapPairBuffers()
    {
        (_activeKeys, _currentKeys) = (_currentKeys, _activeKeys);
        (_activeSet, _currentSet) = (_currentSet, _activeSet);
    }

    private void EnsureSlotCapacity()
    {
        if (_slotCount <= _bodies.Length)
        {
            return;
        }

        var capacity = _bodies.Length * 2;
        Array.Resize(ref _bodies, capacity);
        Array.Resize(ref _order, capacity);
        Array.Resize(ref _keys, capacity);
    }

    private readonly record struct Contact(int A, int B, BoxContact Shape, bool IsSensor);
}


