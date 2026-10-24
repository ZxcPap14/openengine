using System.Numerics;
using OpenEngine.Contracts.Input;
using OpenEngine.Core.Input;
using Xunit;

namespace OpenEngine.Core.Tests;

public class InputActionTests
{
    [Fact]
    public void A_digital_action_is_down_while_any_of_its_sources_is_down()
    {
        var map = new InputActionMap();
        map.Add("Jump").Bind(Key.Space).Bind(GamepadButton.A);
        var input = new FakeInputSource();
        var actions = new InputActions(map);

        actions.Update(input);
        Assert.False(actions.IsDown("Jump"));

        input.Press(Key.Space);
        input.Update();
        actions.Update(input);
        Assert.True(actions.IsDown("Jump"));

        input.Release(Key.Space);
        input.SetGamepad(0, Pad(GamepadButton.A, GamepadButton.A));
        input.Update();
        actions.Update(input);
        Assert.True(actions.IsDown("Jump"));
    }

    [Fact]
    public void Merged_sources_report_one_press_even_when_two_go_down_on_the_same_frame()
    {
        var map = new InputActionMap();
        map.Add("Jump").Bind(Key.Space).Bind(GamepadButton.A);
        var input = new FakeInputSource();
        var actions = new InputActions(map);

        actions.Update(input);
        input.Press(Key.Space);
        input.SetGamepad(0, Pad(GamepadButton.A, GamepadButton.A));
        input.Update();
        actions.Update(input);

        Assert.True(actions.WasPressed("Jump"));

        input.Release(Key.Space);
        input.Update();
        actions.Update(input);

        Assert.True(actions.IsDown("Jump"));
        Assert.False(actions.WasPressed("Jump"));
    }

    [Fact]
    public void A_press_edge_lasts_exactly_one_frame()
    {
        var map = new InputActionMap();
        map.Add("Jump").Bind(Key.Space);
        var input = new FakeInputSource();
        var actions = new InputActions(map);
        var jump = actions.IndexOf("Jump");

        actions.Update(input);
        Assert.False(actions.WasPressed(jump));

        input.Press(Key.Space);
        input.Update();
        actions.Update(input);
        Assert.True(actions.WasPressed(jump));

        actions.Update(input);
        Assert.False(actions.WasPressed(jump));
        Assert.True(actions.IsDown(jump));
    }

    [Fact]
    public void A_key_pair_forms_an_axis()
    {
        var map = new InputActionMap();
        map.Add("Move").BindAxis(Key.A, Key.D);
        var input = new FakeInputSource();
        var actions = new InputActions(map);

        actions.Update(input);
        Assert.Equal(0f, actions.Value("Move"));
        Assert.False(actions.IsDown("Move"));

        input.Press(Key.D);
        input.Update();
        actions.Update(input);
        Assert.Equal(1f, actions.Value("Move"));
        Assert.True(actions.IsDown("Move"));
        Assert.True(actions.WasPressed("Move"));

        input.Press(Key.A);
        input.Update();
        actions.Update(input);
        Assert.Equal(0f, actions.Value("Move"));

        input.Release(Key.D);
        input.Update();
        actions.Update(input);
        Assert.Equal(-1f, actions.Value("Move"));
    }

    [Fact]
    public void The_stick_adds_to_the_axis_and_the_sum_is_clamped()
    {
        var map = new InputActionMap();
        map.Add("Move").BindAxis(Key.A, Key.D).BindStick(StickAxis.LeftStickX);
        var input = new FakeInputSource();
        var actions = new InputActions(map);

        input.SetGamepad(0, PadWithStick(0.5f));
        input.Update();
        actions.Update(input);
        Assert.Equal(0.5f, actions.Value("Move"));

        input.Press(Key.D);
        input.Update();
        actions.Update(input);
        Assert.Equal(1f, actions.Value("Move"));

        input.SetGamepad(0, PadWithStick(-1f));
        input.Update();
        actions.Update(input);
        Assert.Equal(0f, actions.Value("Move"));
    }

    [Fact]
    public void A_stick_alone_presses_an_axis_action()
    {
        var map = new InputActionMap();
        map.Add("Move").BindStick(StickAxis.LeftStickX);
        var input = new FakeInputSource();
        var actions = new InputActions(map);

        actions.Update(input);
        Assert.False(actions.IsDown("Move"));

        input.SetGamepad(0, PadWithStick(0.9f));
        input.Update();
        actions.Update(input);
        Assert.True(actions.IsDown("Move"));
        Assert.True(actions.WasPressed("Move"));
    }

    [Fact]
    public void A_gamepad_action_ignores_disconnected_slots()
    {
        var map = new InputActionMap();
        map.Add("Fire").Bind(GamepadButton.X);
        var input = new FakeInputSource(gamepadSlots: 2);
        var actions = new InputActions(map);

        actions.Update(input);
        Assert.False(actions.IsDown("Fire"));

        input.SetGamepad(1, Pad(GamepadButton.X, GamepadButton.X));
        input.Update();
        actions.Update(input);
        Assert.True(actions.IsDown("Fire"));
    }

    [Fact]
    public void A_mouse_button_works_as_a_digital_source()
    {
        var map = new InputActionMap();
        map.Add("Fire").Bind(MouseButton.Left);
        var input = new FakeInputSource();
        var actions = new InputActions(map);

        actions.Update(input);
        Assert.False(actions.IsDown("Fire"));

        input.MouseDown(MouseButton.Left);
        input.Update();
        actions.Update(input);
        Assert.True(actions.IsDown("Fire"));
        Assert.Equal(1f, actions.Value("Fire"));
    }

    [Fact]
    public void Rebinding_moves_the_action_to_the_new_sources()
    {
        var map = new InputActionMap();
        map.Add("Jump").Bind(Key.Space);
        var input = new FakeInputSource();
        var actions = new InputActions(map);

        map.Rebind("Jump").Bind(Key.W).Bind(GamepadButton.A);

        input.Press(Key.Space);
        input.Update();
        actions.Update(input);
        Assert.False(actions.IsDown("Jump"));

        input.Release(Key.Space);
        input.Press(Key.W);
        input.Update();
        actions.Update(input);
        Assert.True(actions.IsDown("Jump"));
    }

    [Fact]
    public void Unknown_action_names_fail_loudly()
    {
        var map = new InputActionMap();
        map.Add("Jump").Bind(Key.Space);
        var actions = new InputActions(map);
        Assert.Throws<ArgumentException>(() => actions.IsDown("Nope"));
        Assert.Throws<ArgumentException>(() => actions.Value("Nope"));
        Assert.Throws<ArgumentException>(() => new ActionBuffer(actions).TryConsume("Nope", 1.0, 0.1f));
    }

    [Fact]
    public void Duplicate_action_names_fail_loudly()
    {
        var map = new InputActionMap();
        map.Add("Jump").Bind(Key.Space);
        Assert.Throws<ArgumentException>(() => map.Add("Jump"));
    }

    [Fact]
    public void Updating_actions_allocates_nothing()
    {
        var map = new InputActionMap();
        map.Add("Jump").Bind(Key.Space).Bind(GamepadButton.A);
        map.Add("Move").BindAxis(Key.A, Key.D).BindStick(StickAxis.LeftStickX);
        map.Add("Fire").Bind(MouseButton.Left);
        var input = new FakeInputSource();
        input.SetGamepad(0, Pad(GamepadButton.A, 0));
        var actions = new InputActions(map);

        input.Update();
        actions.Update(input);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var before = GC.GetAllocatedBytesForCurrentThread();

        input.Press(Key.Space);
        input.Update();
        actions.Update(input);

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    private static GamepadState Pad(GamepadButton buttons, GamepadButton pressed) =>
        new(true, Vector2.Zero, Vector2.Zero, 0f, 0f, buttons, pressed, 0);

    private static GamepadState PadWithStick(float stickX) =>
        new(true, new Vector2(stickX, 0f), Vector2.Zero, 0f, 0f, 0, 0, 0);
}
