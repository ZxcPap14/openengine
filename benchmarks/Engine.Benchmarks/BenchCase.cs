namespace OpenEngine.Benchmarks;

/// <summary>One number a scenario reports besides its time.</summary>
/// <param name="Name">Stable metric name, for example <c>sprites.draws.50k</c>.</param>
/// <param name="Value">Measured value.</param>
/// <param name="Unit"><c>ms</c>, <c>bytes</c> or <c>count</c>.</param>
internal readonly record struct BenchMetric(string Name, double Value, string Unit);

/// <summary>
/// A scenario the runner times. <see cref="Iterate"/> must do the work once and allocate nothing
/// in steady state unless the scenario is about allocation.
/// </summary>
internal abstract class BenchCase : IDisposable
{
    /// <summary>Stable scenario name, also the name of its time metric.</summary>
    public abstract string Name { get; }

    /// <summary>Prepares data; not timed.</summary>
    public virtual void Setup()
    {
    }

    /// <summary>Runs the scenario once.</summary>
    public abstract void Iterate();

    /// <summary>
    /// Lower bound on the iterations in one sample. A scenario that allocates needs several
    /// iterations for GC noise to average out, even when one iteration is slow.
    /// </summary>
    public virtual int MinIterations => 10;

    /// <summary>Extra metrics produced by the last <see cref="Iterate"/> call.</summary>
    public virtual IReadOnlyList<BenchMetric> ExtraMetrics => [];

    /// <summary>Releases resources held by the scenario.</summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases scenario resources.</summary>
    /// <param name="disposing">True when called from <see cref="Dispose()"/>.</param>
    protected virtual void Dispose(bool disposing)
    {
    }
}
