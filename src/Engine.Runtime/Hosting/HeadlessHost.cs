using OpenEngine.Runtime.Timing;

namespace OpenEngine.Runtime.Hosting;

/// <summary>
/// Minimal host without a window or a renderer. Exists so the loop, timing and module loading
/// can run in CI and in tests before any graphics code is written.
/// </summary>
public sealed class HeadlessHost
{
    /// <summary>Creates a host that ticks at the given fixed rate.</summary>
    public HeadlessHost(double fixedDelta = 1d / 60d)
    {
        Clock = new FixedStepClock(fixedDelta);
    }

    /// <summary>Fixed-step clock owned by the host.</summary>
    public FixedStepClock Clock { get; }

    /// <summary>Raised once per fixed step.</summary>
    public event Action? Tick;

    /// <summary>Runs exactly <paramref name="ticks"/> fixed steps.</summary>
    public void Run(int ticks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ticks);

        for (var i = 0; i < ticks; i++)
        {
            Clock.Advance(Clock.FixedDelta);
            Tick?.Invoke();
        }
    }
}
