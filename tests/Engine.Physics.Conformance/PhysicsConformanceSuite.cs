using System.Numerics;
using OpenEngine.Contracts.Physics;
using Xunit;

namespace OpenEngine.Physics.Conformance;

/// <summary>
/// Implementation-agnostic tests for <see cref="IPhysicsWorld"/>. Derive from this class in the
/// test project of a physics implementation: every <c>[Fact]</c> is inherited, and features the
/// implementation does not declare are rejected or skipped through <see cref="PhysicsCapabilities"/>.
/// </summary>
/// <remarks>
/// A suite that only the default implementation passes proves nothing. The point of this class is
/// that an adapter over a full engine and the minimal AABB world answer the same questions the same
/// way, so a game can swap one for the other.
/// </remarks>
public abstract class PhysicsConformanceSuite
{
    /// <summary>Gravity used by tests that need it, in units per second squared.</summary>
    protected static readonly Vector2 DefaultGravity = new(0f, 980f);

    /// <summary>Creates an empty world of the implementation under test.</summary>
    /// <returns>A new world; the caller disposes it.</returns>
    protected abstract IPhysicsWorld CreateWorld();

    /// <summary>Body handle is alive, can be read, and dies together with the world entry.</summary>
    [Fact]
    public void Creates_reads_and_destroys_a_body()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var body = world.CreateBody(Box(BodyType.Static, Vector2.Zero));

        Assert.True(world.IsAlive(body));
        Assert.Equal(1, world.BodyCount);
        Assert.True(body.IsValid);

        world.DestroyBody(body);

        Assert.False(world.IsAlive(body));
        Assert.Equal(0, world.BodyCount);
        Assert.Throws<InvalidOperationException>(() => world.GetState(body));
    }

    /// <summary>A destroyed slot is not handed out with the old generation.</summary>
    [Fact]
    public void Reused_slot_does_not_revive_a_stale_handle()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var first = world.CreateBody(Box(BodyType.Static, Vector2.Zero));
        world.DestroyBody(first);
        var second = world.CreateBody(Box(BodyType.Static, Vector2.Zero));

        Assert.False(world.IsAlive(first));
        Assert.True(world.IsAlive(second));
        Assert.NotEqual(first, second);
    }

    /// <summary>Static bodies ignore gravity.</summary>
    [Fact]
    public void Static_body_does_not_move()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var body = world.CreateBody(Box(BodyType.Static, new Vector2(10f, 20f)));

        Step(world, 60);

        var state = world.GetState(body);
        Assert.Equal(10f, state.Position.X, 3);
        Assert.Equal(20f, state.Position.Y, 3);
    }

    /// <summary>Gravity accelerates dynamic bodies downwards.</summary>
    [Fact]
    public void Dynamic_body_falls_under_gravity()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var body = world.CreateBody(Box(BodyType.Dynamic, Vector2.Zero));

        Step(world, 30);

        var state = world.GetState(body);
        Assert.True(state.Position.Y > 20f, $"expected a fall, got y={state.Position.Y}");
        Assert.True(state.Velocity.Y > 0f);
    }

    /// <summary>A dynamic box comes to rest on a static floor instead of sinking through it.</summary>
    [Fact]
    public void Dynamic_body_rests_on_a_static_floor()
    {
        using var scope = NewWorld();
        var world = scope.World;

        world.CreateBody(Box(BodyType.Static, new Vector2(0f, 100f), new Vector2(200f, 10f)));
        var box = world.CreateBody(Box(BodyType.Dynamic, new Vector2(0f, 20f)));

        Step(world, 240);

        var state = world.GetState(box);
        Assert.InRange(state.Position.Y, 80f, 84f);
        Assert.True(System.MathF.Abs(state.Velocity.Y) < 5f, $"velocity after rest: {state.Velocity.Y}");
    }

    /// <summary>Three boxes on a floor keep their order and do not sink into each other.</summary>
    [Fact]
    public void Stack_of_boxes_stays_stacked()
    {
        using var scope = NewWorld();
        var world = scope.World;

        world.CreateBody(Box(BodyType.Static, new Vector2(0f, 100f), new Vector2(200f, 10f)));
        var bottom = world.CreateBody(Box(BodyType.Dynamic, new Vector2(0f, 82f)));
        var middle = world.CreateBody(Box(BodyType.Dynamic, new Vector2(0f, 66f)));
        var top = world.CreateBody(Box(BodyType.Dynamic, new Vector2(0f, 50f)));

        Step(world, 600);

        Assert.InRange(world.GetState(bottom).Position.Y, 80f, 84f);
        Assert.InRange(world.GetState(middle).Position.Y, 64f, 68f);
        Assert.InRange(world.GetState(top).Position.Y, 48f, 52f);
    }

    /// <summary>Kinematic bodies move with their velocity but ignore gravity and contacts.</summary>
    [Fact]
    public void Kinematic_body_moves_with_its_velocity()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var body = world.CreateBody(Box(BodyType.Kinematic, Vector2.Zero) with
        {
            Velocity = new Vector2(60f, 0f),
        });

        Step(world, 60);

        Assert.Equal(60f, world.GetState(body).Position.X, 1);
    }

    /// <summary>A sensor reports a contact and lets the other body pass through.</summary>
    [Fact]
    public void Sensor_reports_a_contact_without_pushing()
    {
        using var scope = NewWorld();
        var world = scope.World;
        if (!world.Capabilities.SupportsSensors)
        {
            return;
        }

        var sensor = world.CreateBody(Box(BodyType.Static, new Vector2(0f, 80f), new Vector2(30f, 6f)) with
        {
            IsSensor = true,
        });
        var box = world.CreateBody(Box(BodyType.Dynamic, new Vector2(0f, 40f)));

        var sawSensorContact = false;
        for (var step = 0; step < 90; step++)
        {
            world.Step(1f / 60f);
            foreach (var contact in world.Contacts)
            {
                if (contact.IsSensor && contact.IsBegin)
                {
                    sawSensorContact = true;
                }
            }
        }

        Assert.True(sawSensorContact, "the sensor never reported a contact");
        Assert.True(world.GetState(box).Position.Y > 100f, "the sensor pushed the body out");
        Assert.True(world.IsAlive(sensor));
    }

    /// <summary>A contact begin event is delivered after a step, with the pair and a normal.</summary>
    [Fact]
    public void Contact_begin_is_reported_after_a_step()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var floor = world.CreateBody(Box(BodyType.Static, new Vector2(0f, 100f), new Vector2(200f, 10f)));
        var box = world.CreateBody(Box(BodyType.Dynamic, new Vector2(0f, 60f)));

        var sawBegin = false;
        for (var step = 0; step < 240 && !sawBegin; step++)
        {
            world.Step(1f / 60f);
            foreach (var contact in world.Contacts)
            {
                if (contact.IsBegin && SamePair(contact, floor, box))
                {
                    sawBegin = true;
                    Assert.True(contact.Penetration > 0f);
                    Assert.True(System.MathF.Abs(contact.Normal.Length() - 1f) < 0.001f);
                }
            }
        }

        Assert.True(sawBegin, "no begin event for a box that landed on the floor");
    }

    /// <summary>Separating two bodies reports an end event.</summary>
    [Fact]
    public void Contact_end_is_reported_when_bodies_separate()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var floor = world.CreateBody(Box(BodyType.Static, new Vector2(0f, 100f), new Vector2(200f, 10f)));
        var box = world.CreateBody(Box(BodyType.Dynamic, new Vector2(0f, 60f)));

        var landed = false;
        for (var step = 0; step < 240 && !landed; step++)
        {
            world.Step(1f / 60f);
            foreach (var contact in world.Contacts)
            {
                if (contact.IsBegin && SamePair(contact, floor, box))
                {
                    landed = true;
                }
            }
        }

        Assert.True(landed);

        world.SetState(box, new BodyState(new Vector2(0f, -1000f), 0f, Vector2.Zero, 0f, default, 0f));
        world.Step(1f / 60f);

        var sawEnd = false;
        foreach (var contact in world.Contacts)
        {
            if (!contact.IsBegin && SamePair(contact, floor, box))
            {
                sawEnd = true;
            }
        }

        Assert.True(sawEnd, "no end event after the box was moved away");
    }

    /// <summary>Layer masks stop a pair from interacting.</summary>
    [Fact]
    public void Layer_mask_prevents_contact()
    {
        using var scope = NewWorld();
        var world = scope.World;

        world.CreateBody(Box(BodyType.Static, new Vector2(0f, 100f), new Vector2(200f, 10f)) with
        {
            Category = 2,
        });
        var box = world.CreateBody(Box(BodyType.Dynamic, new Vector2(0f, 60f)) with
        {
            Category = 1,
            CollisionMask = 1,
        });

        Step(world, 120);

        Assert.True(world.GetState(box).Position.Y > 200f, "the body stopped on a floor its mask excludes");
    }

    /// <summary>Zero gravity scale keeps a body floating.</summary>
    [Fact]
    public void Gravity_scale_zero_keeps_a_body_in_place()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var body = world.CreateBody(Box(BodyType.Dynamic, new Vector2(5f, 5f)) with { GravityScale = 0f });

        Step(world, 60);

        Assert.Equal(5f, world.GetState(body).Position.Y, 2);
    }

    /// <summary>The nearest box is hit and nothing behind it is returned.</summary>
    [Fact]
    public void Raycast_returns_the_nearest_box()
    {
        using var scope = NewWorld();
        var world = scope.World;
        if (!world.Capabilities.SupportsRaycast)
        {
            return;
        }

        var near = world.CreateBody(Box(BodyType.Static, new Vector2(100f, 0f), new Vector2(10f, 10f)));
        world.CreateBody(Box(BodyType.Static, new Vector2(200f, 0f), new Vector2(10f, 10f)));
        world.CreateBody(Box(BodyType.Static, new Vector2(300f, 0f), new Vector2(10f, 10f)));

        var hit = world.Raycast(new Vector2(0f, 0f), new Vector2(1f, 0f), 1000f, out var result);

        Assert.True(hit);
        Assert.Equal(near, result.Body);
        Assert.Equal(90f, result.Distance, 1);
        Assert.Equal(90f, result.Point.X, 1);
    }

    /// <summary>A ray that crosses nothing reports a miss.</summary>
    [Fact]
    public void Raycast_reports_a_miss()
    {
        using var scope = NewWorld();
        var world = scope.World;
        if (!world.Capabilities.SupportsRaycast)
        {
            return;
        }

        world.CreateBody(Box(BodyType.Static, new Vector2(100f, 0f), new Vector2(10f, 10f)));

        Assert.False(world.Raycast(new Vector2(0f, 500f), new Vector2(1f, 0f), 1000f, out _));
    }

    /// <summary>Joints exist or are rejected loudly, never silently ignored.</summary>
    [Fact]
    public void Joints_are_supported_or_rejected()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var bodyA = world.CreateBody(Box(BodyType.Dynamic, new Vector2(-50f, 0f)));
        var bodyB = world.CreateBody(Box(BodyType.Dynamic, new Vector2(50f, 0f)));

        if (!world.Capabilities.SupportsJoints)
        {
            Assert.Throws<NotSupportedException>(() => world.CreateJoint(JointDesc.Distance(bodyA, bodyB, 100f)));
            return;
        }

        var joint = world.CreateJoint(JointDesc.Distance(bodyA, bodyB, 100f));

        Assert.True(joint.IsValid);
        Assert.Equal(1, world.JointCount);

        world.DestroyJoint(joint);

        Assert.Equal(0, world.JointCount);
    }

    /// <summary>A distance joint keeps two bodies at the requested distance.</summary>
    [Fact]
    public void Distance_joint_keeps_bodies_at_its_length()
    {
        using var scope = NewWorld(gravity: Vector2.Zero);
        var world = scope.World;
        if (!world.Capabilities.SupportsJoints)
        {
            return;
        }

        var bodyA = world.CreateBody(Box(BodyType.Dynamic, new Vector2(-50f, 0f)));
        var bodyB = world.CreateBody(Box(BodyType.Dynamic, new Vector2(50f, 0f)));
        world.CreateJoint(JointDesc.Distance(bodyA, bodyB, 100f));

        Step(world, 120);

        var distance = Vector2.Distance(world.GetState(bodyA).Position, world.GetState(bodyB).Position);
        Assert.InRange(distance, 98f, 102f);
    }

    /// <summary>Circles exist or are rejected loudly.</summary>
    [Fact]
    public void Circles_are_supported_or_rejected()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var desc = new BodyDesc
        {
            Type = BodyType.Dynamic,
            Shape = ShapeDesc.Circle(8f),
            Position = Vector2.Zero,
        };

        if (!world.Capabilities.SupportsCircles)
        {
            Assert.Throws<NotSupportedException>(() => world.CreateBody(desc));
            return;
        }

        var circle = world.CreateBody(desc);
        Step(world, 30);

        Assert.True(world.GetState(circle).Position.Y > 10f);
    }

    /// <summary>The previous pose is kept so a renderer can interpolate between steps.</summary>
    [Fact]
    public void Previous_pose_is_recorded_for_interpolation()
    {
        using var scope = NewWorld(gravity: Vector2.Zero);
        var world = scope.World;

        var body = world.CreateBody(Box(BodyType.Dynamic, Vector2.Zero) with
        {
            Velocity = new Vector2(60f, 0f),
        });

        world.Step(1f / 60f);

        var state = world.GetState(body);
        Assert.Equal(0f, state.PreviousPosition.X, 3);
        Assert.Equal(1f, state.Position.X, 2);
        Assert.Equal(0.5f, state.InterpolatePosition(0.5f).X, 2);
    }

    /// <summary>Ten thousand steps keep a resting body near its rest pose.</summary>
    [Fact]
    public void Bodies_are_stable_after_ten_thousand_steps()
    {
        using var scope = NewWorld();
        var world = scope.World;

        world.CreateBody(Box(BodyType.Static, new Vector2(0f, 100f), new Vector2(200f, 10f)));
        var box = world.CreateBody(Box(BodyType.Dynamic, new Vector2(0f, 82f)));

        Step(world, 10_000);

        var state = world.GetState(box);
        Assert.True(float.IsFinite(state.Position.X) && float.IsFinite(state.Position.Y));
        Assert.InRange(state.Position.Y, 80f, 85f);
        Assert.True(System.MathF.Abs(state.Velocity.Y) < 10f);
    }

    /// <summary>Two identically built worlds end in the same state.</summary>
    [Fact]
    public void Identical_setups_produce_identical_state()
    {
        using var first = NewWorld();
        using var second = NewWorld();
        var firstState = SimulateAndHash(first.World);
        var secondState = SimulateAndHash(second.World);

        Assert.Equal(firstState, secondState);
    }

    /// <summary>A step must advance time, not go backwards or stay still.</summary>
    [Fact]
    public void Non_positive_step_is_rejected()
    {
        using var scope = NewWorld();
        var world = scope.World;

        Assert.Throws<ArgumentOutOfRangeException>(() => world.Step(0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Step(-1f / 60f));
    }

    /// <summary>Creates a body description with sane defaults for the suite.</summary>
    /// <param name="type">Body type.</param>
    /// <param name="position">Centre position.</param>
    /// <param name="halfExtents">Box half extents; defaults to an 8-unit box.</param>
    /// <returns>The description.</returns>
    protected static BodyDesc Box(BodyType type, Vector2 position, Vector2? halfExtents = null) => new()
    {
        Type = type,
        Shape = ShapeDesc.Box(halfExtents ?? new Vector2(8f, 8f)),
        Position = position,
    };

    /// <summary>Creates a world with the given gravity.</summary>
    /// <param name="gravity">Gravity; defaults to <see cref="DefaultGravity"/>.</param>
    /// <returns>A scope that disposes the world.</returns>
    protected PhysicsWorldScope NewWorld(Vector2? gravity = null)
    {
        var world = CreateWorld();
        world.Gravity = gravity ?? DefaultGravity;
        return new PhysicsWorldScope(world);
    }

    /// <summary>Runs the world for a number of fixed steps.</summary>
    /// <param name="world">World to step.</param>
    /// <param name="steps">Number of steps.</param>
    protected static void Step(IPhysicsWorld world, int steps)
    {
        for (var step = 0; step < steps; step++)
        {
            world.Step(1f / 60f);
        }
    }

    private static bool SamePair(in ContactEvent contact, BodyHandle first, BodyHandle second) =>
        (contact.BodyA == first && contact.BodyB == second) || (contact.BodyA == second && contact.BodyB == first);

    private static ulong SimulateAndHash(IPhysicsWorld world)
    {
        world.Gravity = DefaultGravity;
        var bodies = new[]
        {
            world.CreateBody(Box(BodyType.Static, new Vector2(0f, 300f), new Vector2(500f, 10f))),
            world.CreateBody(Box(BodyType.Dynamic, new Vector2(-80f, 200f)) with { Velocity = new Vector2(40f, 0f) }),
            world.CreateBody(Box(BodyType.Dynamic, new Vector2(-40f, 240f)) with { Friction = 0.2f, Restitution = 0.3f }),
            world.CreateBody(Box(BodyType.Dynamic, new Vector2(20f, 180f)) with { Density = 2f }),
            world.CreateBody(Box(BodyType.Kinematic, new Vector2(80f, 250f)) with { Velocity = new Vector2(-10f, 0f) }),
        };

        Step(world, 400);

        var hash = 1469598103934665603UL;
        foreach (var body in bodies)
        {
            var state = world.GetState(body);
            hash = Mix(hash, state.Position.X);
            hash = Mix(hash, state.Position.Y);
            hash = Mix(hash, state.Velocity.X);
            hash = Mix(hash, state.Velocity.Y);
        }

        return hash;
    }

    private static ulong Mix(ulong hash, float value)
    {
        hash ^= BitConverter.SingleToUInt32Bits(value);
        return hash * 1099511628211UL;
    }
}

/// <summary>Disposes a world that happens to implement <see cref="IDisposable"/>.</summary>
public sealed class PhysicsWorldScope : IDisposable
{
    private readonly IPhysicsWorld _world;

    /// <summary>Wraps a world.</summary>
    /// <param name="world">World to own.</param>
    public PhysicsWorldScope(IPhysicsWorld world)
    {
        _world = world ?? throw new ArgumentNullException(nameof(world));
        World = world;
    }

    /// <summary>The wrapped world.</summary>
    public IPhysicsWorld World { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_world is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}

