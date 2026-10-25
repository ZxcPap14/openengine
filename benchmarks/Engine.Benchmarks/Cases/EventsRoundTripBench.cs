using OpenEngine.Core.Events;

namespace OpenEngine.Benchmarks.Cases;

/// <summary>
/// Measures a full event round-trip: 256 fixed-size events published by gameplay rules and read
/// back by a subscriber — publish, ring wrap and drain, the per-frame cost of a typed channel.
/// </summary>
internal sealed class EventsRoundTripBench : BenchCase
{
    private const int Events = 256;

    private EventChannel<Ping> _queue = null!;
    private int _received;

    /// <inheritdoc />
    public override string Name => $"events.roundtrip.{Events}";

    /// <inheritdoc />
    public override void Setup()
    {
        _queue = new EventChannel<Ping>(Events);
        RoundTrip(); // warm up the delegate
    }

    /// <inheritdoc />
    public override void Iterate() => RoundTrip();

    private void RoundTrip()
    {
        for (var i = 0; i < Events; i++)
        {
            _queue.Publish(new Ping(i, i * 0.5f));
        }

        while (_queue.TryRead(out var ping))
        {
            _received += ping.Id;
        }
    }

    private readonly record struct Ping(int Id, float Weight);
}
