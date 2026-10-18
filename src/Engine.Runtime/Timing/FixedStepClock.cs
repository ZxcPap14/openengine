namespace OpenEngine.Runtime.Timing;

/// <summary>
/// Turns variable frame time into a whole number of fixed simulation steps and keeps the
/// remainder for render interpolation. The step count is capped so a long stall cannot turn
/// into an ever-growing catch-up loop.
/// </summary>
public sealed class FixedStepClock
{
    /// <summary>Steps that may run in one call before the rest is dropped.</summary>
    public const int DefaultMaxStepsPerCall = 8;

    /// <summary>Creates a clock with a fixed step length in seconds.</summary>
    public FixedStepClock(double fixedDelta, int maxStepsPerCall = DefaultMaxStepsPerCall)
    {
        if (fixedDelta <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fixedDelta), fixedDelta, "Fixed delta must be positive.");
        }

        if (maxStepsPerCall <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxStepsPerCall), maxStepsPerCall, "Step cap must be positive.");
        }

        FixedDelta = fixedDelta;
        MaxStepsPerCall = maxStepsPerCall;
    }

    /// <summary>Length of one simulation step in seconds.</summary>
    public double FixedDelta { get; }

    /// <summary>Maximum number of steps produced by a single <see cref="Advance"/> call.</summary>
    public int MaxStepsPerCall { get; }

    /// <summary>Time not yet consumed by a step, in seconds.</summary>
    public double Accumulator { get; private set; }

    /// <summary>Total number of completed steps.</summary>
    public long Tick { get; private set; }

    /// <summary>Steps that were discarded because the step cap was hit.</summary>
    public long DroppedSteps { get; private set; }

    /// <summary>Remainder as a fraction of a step, in [0, 1).</summary>
    public double Alpha => FixedDelta <= 0 ? 0 : Accumulator / FixedDelta;

    /// <summary>Adds elapsed time and returns how many steps to run.</summary>
    public int Advance(double deltaSeconds)
    {
        if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds), deltaSeconds, "Delta must be finite and non-negative.");
        }

        Accumulator += deltaSeconds;

        var steps = (int)System.Math.Floor(Accumulator / FixedDelta);
        if (steps > MaxStepsPerCall)
        {
            DroppedSteps += steps - MaxStepsPerCall;
            steps = MaxStepsPerCall;
            Accumulator = steps * FixedDelta;
        }

        Tick += steps;
        Accumulator -= steps * FixedDelta;

        if (Accumulator < 0)
        {
            Accumulator = 0;
        }

        return steps;
    }
}
