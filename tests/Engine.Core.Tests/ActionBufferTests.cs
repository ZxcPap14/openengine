using OpenEngine.Contracts.Input;
using OpenEngine.Core.Input;
using Xunit;

namespace OpenEngine.Core.Tests;

public class ActionBufferTests
{
    [Fact]
    public void A_press_within_the_window_is_consumed()
    {
        var (buffer, actions, input) = Create();

        Press(input, actions, buffer, elapsed: 1.0);
        Assert.True(buffer.TryConsume("Jump", elapsed: 1.08, window: 0.12f));
    }

    [Fact]
    public void A_press_older_than_the_window_is_dropped()
    {
        var (buffer, actions, input) = Create();

        Press(input, actions, buffer, elapsed: 1.0);
        Assert.False(buffer.TryConsume("Jump", elapsed: 1.5, window: 0.12f));
    }

    [Fact]
    public void Without_a_press_nothing_is_consumed()
    {
        var (buffer, actions, input) = Create();

        input.Update();
        actions.Update(input);
        buffer.Update(1.0);

        Assert.False(buffer.TryConsume("Jump", 1.1, 0.12f));
    }

    [Fact]
    public void A_press_is_spent_by_one_consumption()
    {
        var (buffer, actions, input) = Create();

        Press(input, actions, buffer, elapsed: 1.0);
        Assert.True(buffer.TryConsume("Jump", 1.05, 0.12f));
        Assert.False(buffer.TryConsume("Jump", 1.06, 0.12f));
    }

    [Fact]
    public void A_repress_after_a_consumption_is_buffered_again()
    {
        var (buffer, actions, input) = Create();

        Press(input, actions, buffer, elapsed: 1.0);
        Assert.True(buffer.TryConsume("Jump", 1.05, 0.12f));

        Release(input, actions);
        Press(input, actions, buffer, elapsed: 1.2);
        Assert.True(buffer.TryConsume("Jump", 1.25, 0.12f));
    }

    [Fact]
    public void A_late_press_replaces_a_still_pending_one()
    {
        var (buffer, actions, input) = Create();

        Press(input, actions, buffer, elapsed: 1.0);
        Release(input, actions);
        Press(input, actions, buffer, elapsed: 1.1);

        // The second press is the one remembered: it is still valid at 1.19, when the
        // first press (1.0, window 0.12) would already have expired.
        Assert.True(buffer.TryConsume("Jump", 1.19, 0.12f));
    }

    [Fact]
    public void Actions_are_buffered_independently()
    {
        var (buffer, actions, input) = Create();

        input.Press(Key.Space);
        input.Update();
        actions.Update(input);
        buffer.Update(1.0);

        Assert.True(buffer.TryConsume("Jump", 1.05, 0.12f));
        Assert.False(buffer.TryConsume("Fire", 1.05, 0.12f));
    }

    [Fact]
    public void A_negative_window_is_rejected()
    {
        var (buffer, _, _) = Create();
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.TryConsume("Jump", 1.0, -0.1f));
    }

    private static (ActionBuffer Buffer, InputActions Actions, FakeInputSource Input) Create()
    {
        var map = new InputActionMap();
        map.Add("Jump").Bind(Key.Space);
        map.Add("Fire").Bind(GamepadButton.X);
        var input = new FakeInputSource();
        var actions = new InputActions(map);
        return (new ActionBuffer(actions), actions, input);
    }

    private static void Press(FakeInputSource input, InputActions actions, ActionBuffer buffer, double elapsed)
    {
        input.Press(Key.Space);
        input.Update();
        actions.Update(input);
        buffer.Update(elapsed);
    }

    private static void Release(FakeInputSource input, InputActions actions)
    {
        input.Release(Key.Space);
        input.Update();
        actions.Update(input);
    }
}
