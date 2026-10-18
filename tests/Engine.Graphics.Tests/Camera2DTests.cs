using System.Numerics;
using OpenEngine.Graphics;
using Xunit;

namespace OpenEngine.Graphics.Tests;

public sealed class Camera2DTests
{
    [Fact]
    public void Maps_world_center_to_ndc_center()
    {
        var camera = new Camera2D { Position = Vector2.Zero, Zoom = 1f, PixelSnap = false };

        var matrix = camera.CreateViewProjection(800, 600);
        var projected = Vector3.Transform(Vector3.Zero, matrix);

        Assert.Equal(0f, projected.X, 5);
        Assert.Equal(0f, projected.Y, 5);
    }

    [Fact]
    public void Maps_screen_edges_by_zoom()
    {
        var camera = new Camera2D { Position = Vector2.Zero, Zoom = 2f, PixelSnap = false };

        var matrix = camera.CreateViewProjection(800, 600);

        // Half of the viewport is 200 world units at zoom 2, so x = 200 is the right edge.
        var right = Vector3.Transform(new Vector3(200, 0, 0), matrix);
        var down = Vector3.Transform(new Vector3(0, 150, 0), matrix);

        Assert.Equal(1f, right.X, 5);
        Assert.Equal(-1f, down.Y, 5);
    }

    [Fact]
    public void Pixel_snap_removes_subpixel_camera_offset()
    {
        var snapped = new Camera2D { Position = new Vector2(0.4f, 0.4f), Zoom = 1f, PixelSnap = true };
        var unsnapped = new Camera2D { Position = new Vector2(0.4f, 0.4f), Zoom = 1f, PixelSnap = false };

        // Orthographic translation is expressed in NDC: 0.4 world units of 800px viewport = 0.001.
        Assert.Equal(0f, snapped.CreateViewProjection(800, 600).M41, 6);
        Assert.Equal(-0.001f, unsnapped.CreateViewProjection(800, 600).M41, 6);
    }

    [Fact]
    public void Rejects_non_positive_zoom()
    {
        var camera = new Camera2D { Zoom = 0f };

        Assert.Throws<InvalidOperationException>(() => camera.CreateViewProjection(800, 600));
    }
}
