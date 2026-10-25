using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;
using OpenEngine.UI;
using Xunit;

namespace OpenEngine.UI.Tests;

public class TextFieldTests
{
    private static readonly TextureHandle Solid = new(7);
    private static readonly Vector4 Gray = new(0.4f, 0.42f, 0.5f, 1f);
    private static readonly UiRect Field = new(20, 20, 120, 24);

    private static MouseState Mouse(Vector2 position, bool pressed = false)
    {
        const uint left = 1u;
        return new MouseState(position, Vector2.Zero, 0f, pressed ? left : 0u, pressed ? left : 0u, 0u);
    }

    // Every position below is picked so the fake 10 px-per-character measure puts the caret
    // at a known index: x = 26 + 10 * index lands the caret right after that character.
    private static Vector2 CaretClick(int index) => new(26 + (10 * index), 32);

    private static TextFieldResult Frame(
        UiContext ui,
        SpriteInstance[] sprites,
        ref string text,
        ref int caret,
        ReadOnlySpan<char> typed = default,
        TextFieldKeys keys = default)
    {
        ui.Begin(Mouse(CaretClick(0)), 200, 100);
        var result = ui.TextField("name", Field, ref text, ref caret, typed, keys, Width, Gray);
        ui.End(sprites);
        return result;
    }

    private static void ClickToFocus(UiContext ui, SpriteInstance[] sprites, ref string text, ref int caret, int index)
    {
        ui.Begin(Mouse(CaretClick(index), pressed: true), 200, 100);
        ui.TextField("name", Field, ref text, ref caret, default, default, Width, Gray);
        ui.End(sprites);
    }

    private static float Width(ReadOnlySpan<char> text) => text.Length * 10f;

    [Fact]
    public void Click_focuses_and_places_caret_at_click()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[64];
        var text = "hello";
        var caret = 0;

        ClickToFocus(ui, sprites, ref text, ref caret, 2);

        Assert.Equal("name", ui.FocusedId);
        Assert.Equal(2, caret);
    }

    [Fact]
    public void Click_without_measure_focuses_and_puts_caret_at_end()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[64];
        var text = "abc";
        var caret = 0;

        ui.Begin(Mouse(new Vector2(30, 30), pressed: true), 200, 100);
        ui.TextField("name", Field, ref text, ref caret, default, default, null, Gray);
        ui.End(sprites);

        Assert.Equal(3, caret);
    }

    [Fact]
    public void Click_elsewhere_drops_focus()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[64];
        var text = "abc";
        var caret = 0;

        ClickToFocus(ui, sprites, ref text, ref caret, 1);
        Assert.NotNull(ui.FocusedId);

        ui.Begin(Mouse(new Vector2(190, 90), pressed: true), 200, 100);
        ui.TextField("name", Field, ref text, ref caret, "nope", default, Width, Gray);
        ui.End(sprites);

        Assert.Null(ui.FocusedId);
        Assert.Equal("abc", text);
    }

    [Fact]
    public void Typing_inserts_at_caret_and_moves_it()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[64];
        var text = "ac";
        var caret = 0;

        ClickToFocus(ui, sprites, ref text, ref caret, 1);
        var result = Frame(ui, sprites, ref text, ref caret, "b");

        Assert.True(result.Changed);
        Assert.Equal("abc", text);
        Assert.Equal(2, caret);
    }

    [Fact]
    public void Control_characters_are_filtered()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[64];
        var text = "";
        var caret = 0;

        ClickToFocus(ui, sprites, ref text, ref caret, 0);
        Frame(ui, sprites, ref text, ref caret, "a\u0001b");

        Assert.Equal("ab", text);
    }

    [Fact]
    public void Backspace_and_delete_remove_around_caret()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[64];
        var text = "abc";
        var caret = 0;
        var backspace = new TextFieldKeys(Backspace: true, Delete: false, Left: false, Right: false, Home: false, End: false, Enter: false);
        var delete = new TextFieldKeys(Backspace: false, Delete: true, Left: false, Right: false, Home: false, End: false, Enter: false);

        ClickToFocus(ui, sprites, ref text, ref caret, 1);
        Frame(ui, sprites, ref text, ref caret, default, backspace);
        Assert.Equal("bc", text);
        Assert.Equal(0, caret);

        Frame(ui, sprites, ref text, ref caret, default, delete);
        Assert.Equal("c", text);
        Assert.Equal(0, caret);
    }

    [Fact]
    public void Arrow_keys_move_and_clamp_the_caret()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[64];
        var text = "abc";
        var caret = 0;
        var left = new TextFieldKeys(false, false, true, false, false, false, false);
        var right = new TextFieldKeys(false, false, false, true, false, false, false);
        var end = new TextFieldKeys(false, false, false, false, false, true, false);
        var home = new TextFieldKeys(false, false, false, false, true, false, false);

        ClickToFocus(ui, sprites, ref text, ref caret, 0);
        Frame(ui, sprites, ref text, ref caret, default, left);
        Assert.Equal(0, caret);

        Frame(ui, sprites, ref text, ref caret, default, right);
        Assert.Equal(1, caret);

        Frame(ui, sprites, ref text, ref caret, default, end);
        Assert.Equal(3, caret);

        Frame(ui, sprites, ref text, ref caret, default, right);
        Assert.Equal(3, caret);

        Frame(ui, sprites, ref text, ref caret, default, home);
        Assert.Equal(0, caret);
    }

    [Fact]
    public void Enter_submits_only_while_focused()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[64];
        var text = "abc";
        var caret = 0;
        var enter = new TextFieldKeys(false, false, false, false, false, false, true);

        var result = Frame(ui, sprites, ref text, ref caret, default, enter);
        Assert.False(result.Submitted);

        ClickToFocus(ui, sprites, ref text, ref caret, 0);
        result = Frame(ui, sprites, ref text, ref caret, default, enter);
        Assert.True(result.Submitted);

        ui.ReleaseFocus();
        result = Frame(ui, sprites, ref text, ref caret, default, enter);
        Assert.False(result.Submitted);
    }

    [Fact]
    public void Idle_focused_frame_allocates_nothing()
    {
        var ui = new UiContext(Solid);
        var sprites = new SpriteInstance[64];
        var text = "hello";
        var caret = 5;

        ClickToFocus(ui, sprites, ref text, ref caret, 5);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var before = GC.GetAllocatedBytesForCurrentThread();
        Frame(ui, sprites, ref text, ref caret);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
