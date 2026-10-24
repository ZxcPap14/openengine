using System.Numerics;
using OpenEngine.Contracts.Physics;
using OpenEngine.Physics.Conformance;
using Xunit;

namespace OpenEngine.Physics.Tests;

/// <summary>Adapter-specific behaviour beyond the shared suite: rotation, joints, layers, rejections.</summary>
public sealed class AetherPhysicsWorldTests
{
    [Fact]
    public void Every_capability_is_declared()
    {
        using var scope = NewWorld();

        var capabilities = scope.World.Capabilities;

        Assert.True(capabilities.SupportsRotation);
        Assert.True(capabilities.SupportsJoints);
        Assert.True(capabilities.SupportsCircles);
        Assert.True(capabilities.SupportsSensors);
        Assert.True(capabilities.SupportsRaycast);
    }

    [Fact]
    public void Begin_normal_points_from_bodyA_to_bodyB()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var floor = world.CreateBody(Box(BodyType.Static, new Vector2(0f, 100f), new Vector2(200f, 10f)));
        var box = world.CreateBody(Box(BodyType.Dynamic, new Vector2(0f, 60f)));

        ContactEvent? begin = null;
        for (var step = 0; step < 240 && begin is null; step++)
        {
            world.Step(1f / 60f);
            foreach (var contact in world.Contacts)
            {
                if (contact.IsBegin && SamePair(contact, floor, box))
                {
                    begin = contact;
                }
            }
        }

        Assert.NotNull(begin);
        // The floor is below the box and Y grows downwards, so the normal points from the floor
        // up at the box (negative Y) and the other way when the pair is ordered the other way.
        var expectedY = begin!.Value.BodyA == floor ? -1f : 1f;
        Assert.Equal(0f, begin.Value.Normal.X, 2);
        Assert.Equal(expectedY, begin.Value.Normal.Y, 2);
    }

    [Fact]
    public void Angular_velocity_rotates_a_dynamic_body()
    {
        using var scope = NewWorld(gravity: Vector2.Zero);
        var world = scope.World;

        var body = world.CreateBody(Box(BodyType.Dynamic, Vector2.Zero) with { AngularVelocity = 1f });

        for (var step = 0; step < 60; step++)
        {
            world.Step(1f / 60f);
        }

        Assert.Equal(1f, world.GetState(body).Rotation, 2);
    }

    [Fact]
    public void Circle_rests_on_a_static_floor()
    {
        using var scope = NewWorld();
        var world = scope.World;

        world.CreateBody(Box(BodyType.Static, new Vector2(0f, 100f), new Vector2(200f, 10f)));
        var circle = world.CreateBody(new BodyDesc
        {
            Type = BodyType.Dynamic,
            Shape = ShapeDesc.Circle(8f),
            Position = new Vector2(0f, 40f),
        });

        for (var step = 0; step < 240; step++)
        {
            world.Step(1f / 60f);
        }

        Assert.InRange(world.GetState(circle).Position.Y, 80f, 84f);
    }

    [Fact]
    public void Gravity_scale_two_falls_twice_as_far()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var plain = world.CreateBody(Box(BodyType.Dynamic, new Vector2(0f, 0f)));
        var doubled = world.CreateBody(Box(BodyType.Dynamic, new Vector2(100f, 0f)) with { GravityScale = 2f });

        for (var step = 0; step < 60; step++)
        {
            world.Step(1f / 60f);
        }

        var plainFall = world.GetState(plain).Position.Y;
        var doubledFall = world.GetState(doubled).Position.Y;
        Assert.True(doubledFall > plainFall * 1.7f, $"scale 1 fell {plainFall}, scale 2 fell {doubledFall}");
    }

    [Fact]
    public void Raycast_respects_the_layer_mask()
    {
        using var scope = NewWorld(gravity: Vector2.Zero);
        var world = scope.World;

        var near = world.CreateBody(Box(BodyType.Static, new Vector2(100f, 0f), new Vector2(10f, 10f)) with { Category = 1 });
        var far = world.CreateBody(Box(BodyType.Static, new Vector2(200f, 0f), new Vector2(10f, 10f)) with { Category = 2 });

        var hit = world.Raycast(new Vector2(0f, 0f), new Vector2(1f, 0f), 1000f, out var result, mask: 2);

        Assert.True(hit);
        Assert.Equal(far, result.Body);
        Assert.NotEqual(near, result.Body);
        Assert.Equal(190f, result.Distance, 1);
    }

    [Fact]
    public void Destroying_a_body_destroys_its_joints()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var bodyA = world.CreateBody(Box(BodyType.Dynamic, new Vector2(-50f, 0f)));
        var bodyB = world.CreateBody(Box(BodyType.Dynamic, new Vector2(50f, 0f)));
        var joint = world.CreateJoint(JointDesc.Distance(bodyA, bodyB, 100f));
        Assert.Equal(1, world.JointCount);

        world.DestroyBody(bodyA);

        Assert.Equal(0, world.JointCount);
        Assert.Throws<InvalidOperationException>(() => world.DestroyJoint(joint));
    }

    [Fact]
    public void Joint_slot_reuse_does_not_revive_a_stale_handle()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var bodyA = world.CreateBody(Box(BodyType.Dynamic, new Vector2(-50f, 0f)));
        var bodyB = world.CreateBody(Box(BodyType.Dynamic, new Vector2(50f, 0f)));

        var first = world.CreateJoint(JointDesc.Distance(bodyA, bodyB, 100f));
        world.DestroyJoint(first);
        var second = world.CreateJoint(JointDesc.Distance(bodyA, bodyB, 100f));

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Distance_range_is_rejected_loudly()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var bodyA = world.CreateBody(Box(BodyType.Dynamic, new Vector2(-50f, 0f)));
        var bodyB = world.CreateBody(Box(BodyType.Dynamic, new Vector2(50f, 0f)));

        Assert.Throws<NotSupportedException>(
            () => world.CreateJoint(JointDesc.Distance(bodyA, bodyB, 100f) with { MinLength = 50f }));
    }

    [Fact]
    public void Zero_length_distance_joint_keeps_the_current_distance()
    {
        using var scope = NewWorld(gravity: Vector2.Zero);
        var world = scope.World;

        var bodyA = world.CreateBody(Box(BodyType.Dynamic, new Vector2(-50f, 0f)));
        var bodyB = world.CreateBody(Box(BodyType.Dynamic, new Vector2(50f, 0f)));
        world.CreateJoint(JointDesc.Distance(bodyA, bodyB));

        for (var step = 0; step < 120; step++)
        {
            world.Step(1f / 60f);
        }

        var distance = Vector2.Distance(world.GetState(bodyA).Position, world.GetState(bodyB).Position);
        Assert.InRange(distance, 98f, 102f);
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(-8f, 0f)]
    [InlineData(8f, -8f)]
    public void Invalid_box_extents_are_rejected(float halfX, float halfY)
    {
        using var scope = NewWorld();

        Assert.Throws<ArgumentException>(
            () => scope.World.CreateBody(Box(BodyType.Static, Vector2.Zero, new Vector2(halfX, halfY))));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-8f)]
    public void Invalid_circle_radius_is_rejected(float radius)
    {
        using var scope = NewWorld();

        Assert.Throws<ArgumentException>(() => scope.World.CreateBody(new BodyDesc
        {
            Type = BodyType.Static,
            Shape = ShapeDesc.Circle(radius),
        }));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    public void Invalid_density_is_rejected(float density)
    {
        using var scope = NewWorld();

        Assert.Throws<ArgumentException>(
            () => scope.World.CreateBody(Box(BodyType.Dynamic, Vector2.Zero) with { Density = density }));
    }

    [Fact]
    public void Invalid_coefficients_are_rejected()
    {
        using var scope = NewWorld();

        Assert.Throws<ArgumentException>(
            () => scope.World.CreateBody(Box(BodyType.Dynamic, Vector2.Zero) with { Restitution = 1.5f }));
        Assert.Throws<ArgumentException>(
            () => scope.World.CreateBody(Box(BodyType.Dynamic, Vector2.Zero) with { Friction = -0.5f }));
    }

    [Fact]
    public void Stale_body_handle_is_rejected()
    {
        using var scope = NewWorld();
        var world = scope.World;

        var body = world.CreateBody(Box(BodyType.Static, Vector2.Zero));
        world.DestroyBody(body);

        Assert.Throws<InvalidOperationException>(() => world.GetState(body));
    }

    private static PhysicsWorldScope NewWorld(Vector2? gravity = null) =>
        new(new AetherPhysicsWorld(gravity ?? new Vector2(0f, 980f)));

    private static BodyDesc Box(BodyType type, Vector2 position, Vector2? halfExtents = null) => new()
    {
        Type = type,
        Shape = ShapeDesc.Box(halfExtents ?? new Vector2(8f, 8f)),
        Position = position,
    };

    private static bool SamePair(in ContactEvent contact, BodyHandle first, BodyHandle second) =>
        (contact.BodyA == first && contact.BodyB == second) || (contact.BodyA == second && contact.BodyB == first);
}
