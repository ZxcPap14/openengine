using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;
using OpenEngine.Graphics.Null;
using OpenEngine.UI;
using Xunit;

namespace OpenEngine.UI.Tests;

public class UiRectTests
{
    [Theory]
    [InlineData(UiAnchor.TopLeft, 10, 20)]
    [InlineData(UiAnchor.CenterLeft, 10, 90)]
    [InlineData(UiAnchor.BottomLeft, 10, 160)]
    [InlineData(UiAnchor.TopRight, 110, 20)]
    [InlineData(UiAnchor.CenterRight, 110, 90)]
    [InlineData(UiAnchor.BottomRight, 110, 160)]
    public void Corner_and_edge_anchors_land_at_the_margin(UiAnchor anchor, int expectedX, int expectedY)
    {
        var rect = UiRect.Anchor(anchor, screenWidth: 128, screenHeight: 192, width: 8, height: 12, marginX: 10, marginY: 20);

        Assert.Equal(expectedX, rect.X);
        Assert.Equal(expectedY, rect.Y);
        Assert.Equal(8, rect.Width);
        Assert.Equal(12, rect.Height);
    }

    [Theory]
    [InlineData(UiAnchor.TopCenter, 60)]
    [InlineData(UiAnchor.Center, 60)]
    [InlineData(UiAnchor.BottomCenter, 60)]
    public void Center_anchors_center_the_rectangle(UiAnchor anchor, int expectedX)
    {
        var rect = UiRect.Anchor(anchor, screenWidth: 128, screenHeight: 192, width: 8, height: 12, marginX: 10, marginY: 20);

        Assert.Equal(expectedX, rect.X);
    }

    [Fact]
    public void Contains_is_inclusive_on_edges()
    {
        var rect = new UiRect(10, 10, 20, 20);

        Assert.True(rect.Contains(new Vector2(10, 10)));
        Assert.True(rect.Contains(new Vector2(29, 29)));
        Assert.False(rect.Contains(new Vector2(30, 30)));
        Assert.False(rect.Contains(new Vector2(9, 10)));
    }

    [Fact]
    public void Inset_shrinks_on_all_sides()
    {
        Assert.Equal(new UiRect(13, 13, 14, 14), new UiRect(10, 10, 20, 20).Inset(3));
    }
}

public class UiContextTests
{
    private static readonly TextureHandle Solid = new(7);
    private static readonly Vector4 Blue = new(0.2f, 0.4f, 0.8f, 1f);

    private static MouseState Mouse(Vector2 position, bool down = false, bool pressed = false, bool released = false)
    {
        const uint left = 1u;
        var buttons = down || pressed ? left : 0u;
        return new MouseState(position, Vector2.Zero, 0f, buttons, pressed ? left : 0u, released ? left : 0u);
    }

    private static UiRect Panel() => new(20, 20, 100, 40);

    [Fact]
    public void A_click_that_starts_and_ends_inside_fires()
    {
        var ui = new UiContext(Solid);
        ui.Begin(Mouse(new Vector2(50, 40), pressed: true), 200, 100);
        ui.Button("play", Panel(), Blue);

        ui.Begin(Mouse(new Vector2(50, 40), down: true), 200, 100);
        ui.Button("play", Panel(), Blue);

        ui.Begin(Mouse(new Vector2(50, 40), released: true), 200, 100);
        var clicked = ui.Button("play", Panel(), Blue);

        Assert.True(clicked);
    }

    [Fact]
    public void A_release_outside_the_button_does_not_fire()
    {
        var ui = new UiContext(Solid);
        ui.Begin(Mouse(new Vector2(50, 40), pressed: true), 200, 100);
        ui.Button("play", Panel(), Blue);

        ui.Begin(Mouse(new Vector2(200, 90), released: true), 200, 100);
        var clicked = ui.Button("play", Panel(), Blue);

        Assert.False(clicked);
    }

    [Fact]
    public void A_press_outside_never_activates_the_button()
    {
        var ui = new UiContext(Solid);
        ui.Begin(Mouse(new Vector2(5, 5), pressed: true), 200, 100);
        ui.Button("play", Panel(), Blue);

        ui.Begin(Mouse(new Vector2(50, 40), released: true), 200, 100);
        var clicked = ui.Button("play", Panel(), Blue);

        Assert.False(clicked);
    }

    [Fact]
    public void Hover_tints_the_button_and_clicking_dims_it()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[8];

        ui.Begin(Mouse(Vector2.Zero), 200, 100);
        ui.Button("play", Panel(), Blue);
        ui.End(sprites);
        var idle = sprites[1].Color;

        ui.Begin(Mouse(new Vector2(50, 40)), 200, 100);
        ui.Button("play", Panel(), Blue);
        ui.End(sprites);
        var hover = sprites[1].Color;

        ui.Begin(Mouse(new Vector2(50, 40), down: true, pressed: true), 200, 100);
        ui.Button("play", Panel(), Blue);
        ui.Begin(Mouse(new Vector2(50, 40), down: true), 200, 100);
        ui.Button("play", Panel(), Blue);
        ui.End(sprites);
        var held = sprites[1].Color;

        Assert.Equal(Blue, idle);
        Assert.NotEqual(idle, hover);
        Assert.NotEqual(hover, held);
    }

    [Fact]
    public void A_checkbox_toggles_its_value_on_click()
    {
        var ui = new UiContext(Solid);
        var value = false;

        ui.Begin(Mouse(new Vector2(30, 30), pressed: true), 200, 100);
        ui.Checkbox("sound", new UiRect(20, 20, 24, 24), ref value, Vector4.One, Vector4.UnitX);

        ui.Begin(Mouse(new Vector2(30, 30), released: true), 200, 100);
        var toggled = ui.Checkbox("sound", new UiRect(20, 20, 24, 24), ref value, Vector4.One, Vector4.UnitX);

        Assert.True(toggled);
        Assert.True(value);

        ui.Begin(Mouse(new Vector2(30, 30), pressed: true), 200, 100);
        ui.Checkbox("sound", new UiRect(20, 20, 24, 24), ref value, Vector4.One, Vector4.UnitX);
        ui.Begin(Mouse(new Vector2(30, 30), released: true), 200, 100);
        ui.Checkbox("sound", new UiRect(20, 20, 24, 24), ref value, Vector4.One, Vector4.UnitX);

        Assert.False(value);
    }

    [Fact]
    public void A_slider_tracks_the_cursor_while_held()
    {
        var ui = new UiContext(Solid);
        var value = 0f;

        ui.Begin(Mouse(new Vector2(50, 30), pressed: true), 200, 100);
        var changed = ui.Slider("volume", new UiRect(10, 20, 100, 20), ref value, 0f, 1f, Vector4.One);

        Assert.True(changed);
        Assert.InRange(value, 0.2f, 0.5f);

        ui.Begin(Mouse(new Vector2(150, 30), down: true), 200, 100);
        ui.Slider("volume", new UiRect(10, 20, 100, 20), ref value, 0f, 1f, Vector4.One);
        Assert.Equal(1f, value);

        ui.Begin(Mouse(new Vector2(150, 30), released: true), 200, 100);
        changed = ui.Slider("volume", new UiRect(10, 20, 100, 20), ref value, 0f, 1f, Vector4.One);

        Assert.False(changed);

        ui.Begin(Mouse(new Vector2(150, 30)), 200, 100);
        ui.Slider("volume", new UiRect(10, 20, 100, 20), ref value, 0f, 1f, Vector4.One);
        Assert.Equal(1f, value);
    }

    [Fact]
    public void Widgets_report_the_mouse_and_stack_in_front_of_each_other()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[8];

        ui.Begin(Mouse(new Vector2(50, 40)), 200, 100);
        ui.Rect(new UiRect(10, 10, 120, 60), Vector4.One);
        ui.Button("play", Panel(), Blue);
        var written = ui.End(sprites);

        Assert.True(ui.IsMouseOverUi);
        Assert.Equal(3, written);
        Assert.True(sprites[2].Depth > sprites[1].Depth);
        Assert.True(sprites[1].Depth > sprites[0].Depth);
    }

    [Fact]
    public void The_mouse_outside_every_widget_leaves_the_world_clickable()
    {
        var ui = new UiContext(Solid);

        ui.Begin(Mouse(new Vector2(199, 99)), 200, 100);
        ui.Rect(new UiRect(10, 10, 100, 60), Vector4.One);

        Assert.False(ui.IsMouseOverUi);
    }

    [Fact]
    public void A_progress_bar_clamps_its_ratio_and_fills_from_the_left()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[4];

        ui.Begin(Mouse(Vector2.Zero), 200, 100);
        ui.ProgressBar(new UiRect(10, 10, 100, 16), 1.5f, Vector4.UnitX);
        var written = ui.End(sprites);

        Assert.Equal(2, written);
        Assert.Equal(10f, sprites[1].Position.X);
        Assert.Equal(110f, sprites[1].Position.X + sprites[1].Size.X);
        Assert.Equal(16f, sprites[1].Size.Y);
    }

    [Fact]
    public void The_frame_resets_between_begins()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[4];

        ui.Begin(Mouse(Vector2.Zero), 200, 100);
        ui.Rect(new UiRect(0, 0, 10, 10), Vector4.One);
        ui.Rect(new UiRect(0, 0, 10, 10), Vector4.One);
        ui.End(sprites);

        ui.Begin(Mouse(Vector2.Zero), 200, 100);
        var written = ui.End(sprites);

        Assert.Equal(0, written);
        Assert.False(ui.IsMouseOverUi);
    }

    [Fact]
    public void Misuse_fails_loudly()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[1];

        Assert.Throws<InvalidOperationException>(() => ui.End(sprites));

        ui.Begin(Mouse(Vector2.Zero), 200, 100);
        ui.Rect(new UiRect(0, 0, 10, 10), Vector4.One);
        ui.Rect(new UiRect(0, 0, 10, 10), Vector4.One);
        Assert.Throws<ArgumentException>(() => ui.End(sprites));

        ui.Begin(Mouse(Vector2.Zero), 200, 100);
        Assert.Throws<ArgumentException>(() => ui.Button("", Panel(), Vector4.One));
        Assert.Throws<ArgumentException>(() => ui.ProgressBar(Panel(), float.NaN, Vector4.One));
    }

    [Fact]
    public void A_frame_of_widgets_allocates_nothing()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[16];

        ui.Begin(Mouse(Vector2.Zero), 200, 100);
        ui.Rect(new UiRect(0, 0, 100, 20), Vector4.One);
        ui.Button("play", Panel(), Blue);
        ui.ProgressBar(new UiRect(20, 80, 100, 12), 0.5f, Vector4.UnitX);
        ui.End(sprites);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var before = GC.GetAllocatedBytesForCurrentThread();

        ui.Begin(Mouse(Vector2.Zero), 200, 100);
        ui.Rect(new UiRect(0, 0, 100, 20), Vector4.One);
        ui.Button("play", Panel(), Blue);
        ui.ProgressBar(new UiRect(20, 80, 100, 12), 0.5f, Vector4.UnitX);
        ui.End(sprites);

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    [Fact]
    public void Ui_quads_go_through_the_sprite_pipeline()
    {
        using var device = new NullGraphicsDevice();
        var ui = new UiContext(device.CreateTexture(1, 1, [255, 255, 255, 255]));
        var sprites = new SpriteInstance[8];

        ui.Begin(Mouse(new Vector2(50, 40)), 200, 100);
        ui.Button("play", Panel(), Blue);
        var written = ui.End(sprites);

        device.BeginFrame(Vector4.Zero);
        device.DrawSprites(sprites.AsSpan(0, written), Matrix4x4.Identity);
        device.EndFrame();

        Assert.Equal(1, device.DrawCalls);
        Assert.Equal(2, device.SpritesSubmitted);
    }
}
