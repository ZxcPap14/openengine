using System.Numerics;
using OpenEngine.Contracts.Physics;
using Xunit;

namespace OpenEngine.Physics.Minimal.Tests;

public sealed class MinimalPhysicsWorldTests
{
    [Fact]
    public void Declares_only_the_features_it_implements()
    {
        var world = new PhysicsWorld();

        Assert.False(world.Capabilities.SupportsRotation);
        Assert.False(world.Capabilities.SupportsJoints);
        Assert.False(world.Capabilities.SupportsCircles);
        Assert.True(world.Capabilities.SupportsSensors);
        Assert.True(world.Capabilities.SupportsRaycast);
    }

    [Fact]
    public void Rejects_a_box_without_extents()
    {
        var world = new PhysicsWorld();

        var desc = new BodyDesc
        {
            Type = BodyType.Static,
            Shape = ShapeDesc.Box(Vector2.Zero),
            Position = Vector2.Zero,
        };

        Assert.Throws<ArgumentException>(() => world.CreateBody(desc));
    }

    [Fact]
    public void Rejects_a_circle_with_a_clear_exception()
    {
        var world = new PhysicsWorld();

        var desc = new BodyDesc
        {
            Type = BodyType.Dynamic,
            Shape = ShapeDesc.Circle(4f),
            Position = Vector2.Zero,
        };

        Assert.Throws<NotSupportedException>(() => world.CreateBody(desc));
    }

    [Fact]
    public void Rejects_invalid_coefficients()
    {
        var world = new PhysicsWorld();

        Assert.Throws<ArgumentException>(() => world.CreateBody(Box() with { Restitution = 2f }));
        Assert.Throws<ArgumentException>(() => world.CreateBody(Box() with { Friction = -1f }));
        Assert.Throws<ArgumentException>(() => world.CreateBody(Box() with { Density = 0f }));
    }

    [Fact]
    public void Raycast_honours_the_layer_mask()
    {
        var world = new PhysicsWorld();
        world.CreateBody(Box() with { Category = 4 });

        Assert.False(world.Raycast(new Vector2(-100f, 0f), Vector2.UnitX, 1000f, out _, mask: 1));
        Assert.True(world.Raycast(new Vector2(-100f, 0f), Vector2.UnitX, 1000f, out var hit, mask: 4));
        Assert.Equal(-8f, hit.Point.X, 3);
        Assert.Equal(0f, hit.Point.Y, 3);
    }

    [Fact]
    public void Raycast_normal_faces_the_ray()
    {
        var world = new PhysicsWorld();
        var body = world.CreateBody(Box() with { Position = new Vector2(100f, 0f) });

        var hit = world.Raycast(new Vector2(0f, 0f), Vector2.UnitX, 1000f, out var result);

        Assert.True(hit);
        Assert.Equal(body, result.Body);
        Assert.Equal(Vector2.UnitX * -1f, result.Normal);
    }

    [Fact]
    public void Destroying_a_body_removes_pending_contacts()
    {
        var world = new PhysicsWorld();
        world.CreateBody(Box() with { Position = new Vector2(0f, 100f) });
        var box = world.CreateBody(Box() with { Type = BodyType.Dynamic, Position = new Vector2(0f, 60f) });

        for (var step = 0; step < 60; step++)
        {
            world.Step(1f / 60f);
        }

        world.DestroyBody(box);
        world.Step(1f / 60f);

        foreach (var contact in world.Contacts)
        {
            Assert.NotEqual(box, contact.BodyA);
            Assert.NotEqual(box, contact.BodyB);
        }
    }

    [Fact]
    public void Handles_a_wall_of_static_tiles_and_some_dynamic_boxes()
    {
        var world = new PhysicsWorld();
        world.Gravity = new Vector2(0f, 980f);
        for (var column = 0; column < 40; column++)
        {
            world.CreateBody(Box() with
            {
                Position = new Vector2(column * 16f, 200f),
                Shape = ShapeDesc.Box(new Vector2(8f, 8f)),
            });
        }

        var boxes = new List<BodyHandle>();
        for (var index = 0; index < 50; index++)
        {
            boxes.Add(world.CreateBody(Box() with
            {
                Type = BodyType.Dynamic,
                Position = new Vector2((index % 10) * 20f, 100f + (index / 10 * 20f)),
            }));
        }

        for (var step = 0; step < 60; step++)
        {
            world.Step(1f / 60f);
        }

        foreach (var box in boxes)
        {
            var position = world.GetState(box).Position;
            Assert.True(float.IsFinite(position.X) && float.IsFinite(position.Y));
        }
    }

    private static BodyDesc Box() => new()
    {
        Type = BodyType.Static,
        Shape = ShapeDesc.Box(new Vector2(8f, 8f)),
    };
}

